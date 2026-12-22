-- =====================================================================
-- Econcenter — V022 — Correções da auditoria V020+V021 (17/12/2026). Roda numa transação (Migrador).
-- P1-01  Limites do bloqueio fixos no banco (3 a 10 erros, mínimo de 5 minutos) e chaves seguranca.* só com cfg_users.
-- P1-02  RLS em todas as tabelas do schema econ: sem sessão provada o app não lê nem grava nada (exceções explícitas:
--        versao_banco e configuracoes, que a tela de entrada lê). econ.usuario_atual() passa a ser privilegiada
--        (lê as tabelas de sessão sem depender do RLS) e o app não lê mais a marca das ligações.
--        Celulares só por funções (autorizar, desativar, registrar acesso): o app perde INSERT/UPDATE.
--        Cópia de segurança: papel próprio só de leitura (econcenter_copia), senha no banco e entregue só a sessão provada.
-- P1-03  TLS: o banco não muda aqui; o Implantador liga ssl e hostssl (Dados/Implantacao/TlsServidor.cs).
-- P2-01  Troca da própria senha exige a prova da senha atual (exceto senha provisória, até 15 min depois de entrar).
-- P2-02  Prova do computador trava a linha do computador (FOR SHARE): a revogação espera, e quem provou espera a revogação.
-- P2-03  Bloqueio por conta E por origem: computador onde a pessoa já entrou tem contador próprio; o resto divide um só.
-- P3-01  Sequências criadas sem corrida (exceção de duplicidade tratada).
-- P3-02  Usuário novo só por econ.criar_usuario (troca obrigatória, resumo conferido); o app perde INSERT em usuarios.
-- Testada sobre V001–V021 em PostgreSQL 16 (17/12/2026).
-- =====================================================================
SET search_path = econ, public;

-- ---------------------------------------------------------------------
-- P3-01  Criar sequência sem corrida
-- ---------------------------------------------------------------------
CREATE FUNCTION econ.garantir_sequencia(p_nome text) RETURNS regclass
LANGUAGE plpgsql SECURITY INVOKER SET search_path = econ, pg_temp AS $$
BEGIN
    IF to_regclass('econ_contadores.' || quote_ident(p_nome)) IS NULL THEN
        BEGIN
            EXECUTE format('CREATE SEQUENCE econ_contadores.%I MINVALUE 0 START 0', p_nome);
        EXCEPTION WHEN duplicate_table OR unique_violation THEN
            NULL;   -- outra conexão criou ao mesmo tempo: usa a dela
        END;
    END IF;
    RETURN ('econ_contadores.' || quote_ident(p_nome))::regclass;
END $$;

CREATE OR REPLACE FUNCTION econ.contador_falhas(p_usuario bigint) RETURNS regclass
LANGUAGE sql SECURITY INVOKER SET search_path = econ, pg_temp AS $$
    SELECT econ.garantir_sequencia('falhas_' || p_usuario)
$$;

CREATE OR REPLACE FUNCTION econ.sequencia_desafio() RETURNS regclass
LANGUAGE sql SECURITY INVOKER SET search_path = econ, pg_temp AS $$
    SELECT econ.garantir_sequencia('desafio_' || (abs(hashtext(pg_backend_pid()::text)) % 4096))
$$;

-- ---------------------------------------------------------------------
-- P2-03  Contador por conta e por origem ("x" = computador desconhecido para esta pessoa)
-- ---------------------------------------------------------------------
CREATE FUNCTION econ.falhas_ler(p_usuario bigint, p_origem text, OUT erros integer, OUT ultimo timestamptz)
LANGUAGE plpgsql SECURITY INVOKER SET search_path = econ, pg_temp AS $$
DECLARE v bigint;
BEGIN
    EXECUTE format('SELECT last_value FROM %s', econ.garantir_sequencia('falhas_' || p_usuario || '_' || p_origem)) INTO v;
    erros := (v % 100)::integer;
    ultimo := CASE WHEN v >= 100 THEN to_timestamp(v / 100) END;
END $$;

CREATE FUNCTION econ.falhas_gravar(p_usuario bigint, p_origem text, p_erros integer) RETURNS void
LANGUAGE plpgsql SECURITY INVOKER SET search_path = econ, pg_temp AS $$
BEGIN
    PERFORM setval(econ.garantir_sequencia('falhas_' || p_usuario || '_' || p_origem),
                   CASE WHEN p_erros <= 0 THEN 0
                        ELSE extract(epoch FROM clock_timestamp())::bigint * 100 + least(p_erros, 99) END, true);
END $$;

-- Zera todas as origens da pessoa (login certo vindo de lá, ou administrador). Mantém a assinatura da V020.
CREATE OR REPLACE FUNCTION econ.falhas_gravar(p_usuario bigint, p_erros integer) RETURNS void
LANGUAGE plpgsql SECURITY INVOKER SET search_path = econ, pg_temp AS $$
DECLARE r record;
BEGIN
    IF p_erros > 0 THEN RAISE EXCEPTION 'Use falhas_gravar(usuario, origem, erros).'; END IF;
    FOR r IN SELECT c.oid::regclass AS s FROM pg_class c
              WHERE c.relnamespace = 'econ_contadores'::regnamespace AND c.relkind = 'S'
                AND (c.relname = 'falhas_' || p_usuario OR c.relname LIKE 'falhas\_' || p_usuario || '\_%')
    LOOP
        PERFORM setval(r.s, 0, true);
    END LOOP;
END $$;

-- O contador "x" de cada pessoa existe desde o cadastro (criado numa transação confirmada): se fosse criado no login,
-- um ROLLBACK do atacante desfaria a própria sequência e o contador recomeçaria do zero.
SELECT econ.garantir_sequencia('falhas_' || id || '_x') FROM econ.usuarios;
CREATE OR REPLACE FUNCTION econ.tg_usuario_contador() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = econ, pg_temp AS $$
BEGIN
    PERFORM econ.garantir_sequencia('falhas_' || NEW.id || '_x');
    RETURN NEW;
END $$;

-- Origem de um login: computador provado onde ESTA pessoa já entrou antes; qualquer outro cai em "x".
CREATE FUNCTION econ.origem_login(p_usuario bigint, p_dispositivo bigint) RETURNS text
LANGUAGE sql STABLE SECURITY INVOKER SET search_path = econ, pg_temp AS $$
    SELECT CASE WHEN p_dispositivo IS NOT NULL AND EXISTS (
                    SELECT 1 FROM econ.sessoes s WHERE s.usuario_id = p_usuario AND s.dispositivo_id = p_dispositivo)
                THEN 'd' || p_dispositivo ELSE 'x' END
$$;

-- ---------------------------------------------------------------------
-- P1-01 + P2-02 + P2-03  Login
-- ---------------------------------------------------------------------
CREATE OR REPLACE FUNCTION econ.entrar(p_login text, p_prova bytea, p_estacao text, p_versao_app text,
                                       p_dispositivo bigint, p_prova_dispositivo bytea, p_verificador_novo bytea)
RETURNS TABLE (resultado text, usuario_id bigint, sessao_id bigint, token text, trocar_senha boolean,
               senha_alterada_em timestamptz, dispositivo_id bigint)
LANGUAGE plpgsql SECURITY DEFINER SET search_path = econ, pg_temp AS $$
DECLARE
    u          record;
    v_max      integer;
    v_min      integer;
    v_ok       boolean := false;
    v_est      bigint;
    v_sessao   bigint;
    v_token    text;
    v_disp     bigint;          -- computador provado (antes de conferir a senha)
    v_origem   text;
    v_erros    integer;
    v_ultimo   timestamptz;
    v_login    text := left(coalesce(btrim(p_login), ''), 100);
    v_estacao  text := left(coalesce(btrim(p_estacao), ''), 100);
    v_desafio  bytea := econ.consumir_desafio();
BEGIN
    -- P1-01: limites fixos no banco, valha o que valer a configuração
    v_max := least(greatest(coalesce((SELECT CASE WHEN valor ~ '^[0-9]{1,4}$' THEN valor::integer END FROM econ.configuracoes WHERE chave = 'seguranca.tentativas_bloqueio'), 5), 3), 10);
    v_min := least(greatest(coalesce((SELECT CASE WHEN valor ~ '^[0-9]{1,5}$' THEN valor::integer END FROM econ.configuracoes WHERE chave = 'seguranca.bloqueio_minutos'), 15), 5), 1440);

    SELECT * INTO u FROM econ.usuarios x WHERE lower(x.login) = lower(v_login) FOR UPDATE;
    IF NOT FOUND OR NOT u.ativo THEN
        RAISE LOG 'econcenter: login recusado (%) em %', CASE WHEN NOT FOUND THEN 'inexistente' ELSE 'inativo' END, v_estacao;
        INSERT INTO econ.tentativas_login (login, estacao, sucesso, motivo)
        VALUES (v_login, v_estacao, false, CASE WHEN NOT FOUND THEN 'login_inexistente' ELSE 'inativo' END);
        RETURN QUERY SELECT 'invalido'::text, NULL::bigint, NULL::bigint, NULL::text, NULL::boolean, NULL::timestamptz, NULL::bigint;
        RETURN;
    END IF;

    -- P2-02/P2-03: o computador é conferido ANTES (e travado contra revogação simultânea); decide a origem do contador
    IF p_dispositivo IS NOT NULL AND v_desafio IS NOT NULL THEN
        SELECT d.id INTO v_disp FROM econ.dispositivos d
         WHERE d.id = p_dispositivo AND d.ativo AND econ.prova_confere(d.verificador, 'econ-disp|', v_desafio, p_prova_dispositivo)
           FOR SHARE;
    END IF;
    v_origem := econ.origem_login(u.id, v_disp);

    SELECT f.erros, f.ultimo INTO v_erros, v_ultimo FROM econ.falhas_ler(u.id, v_origem) f;
    IF (v_erros >= v_max AND v_ultimo + make_interval(mins => v_min) > now()) THEN
        RAISE LOG 'econcenter: login bloqueado de % em % (origem %)', v_login, v_estacao, v_origem;
        INSERT INTO econ.tentativas_login (login, estacao, sucesso, motivo) VALUES (v_login, v_estacao, false, 'bloqueado');
        RETURN QUERY SELECT 'bloqueado'::text, NULL::bigint, NULL::bigint, NULL::text, NULL::boolean, NULL::timestamptz, NULL::bigint;
        RETURN;
    END IF;
    IF v_erros >= v_max THEN v_erros := 0; END IF;

    IF v_desafio IS NULL THEN
        INSERT INTO econ.tentativas_login (login, estacao, sucesso, motivo) VALUES (v_login, v_estacao, false, 'sem_desafio');
        RETURN QUERY SELECT 'invalido'::text, NULL::bigint, NULL::bigint, NULL::text, NULL::boolean, NULL::timestamptz, NULL::bigint;
        RETURN;
    END IF;

    BEGIN
        v_ok := u.senha_hash LIKE 'pbkdf2-sha256-v$%'
                AND econ.prova_confere(decode(split_part(u.senha_hash, '$', 4), 'base64'), 'econ-login|', v_desafio, p_prova);
    EXCEPTION WHEN OTHERS THEN
        v_ok := false;
    END;

    IF NOT v_ok THEN
        v_erros := v_erros + 1;
        PERFORM econ.falhas_gravar(u.id, v_origem, v_erros);   -- sequência: não volta com ROLLBACK
        RAISE LOG 'econcenter: senha incorreta para % em % (origem %, % seguidas)', v_login, v_estacao, v_origem, v_erros;
        UPDATE econ.usuarios x SET tentativas_falhas = v_erros,
               bloqueado_ate = CASE WHEN v_erros >= v_max AND v_origem = 'x' THEN now() + make_interval(mins => v_min) END
         WHERE x.id = u.id;
        INSERT INTO econ.tentativas_login (login, estacao, sucesso, motivo) VALUES (v_login, v_estacao, false, 'senha_incorreta');
        RETURN QUERY SELECT CASE WHEN v_erros >= v_max THEN 'bloqueado' ELSE 'invalido' END,
                            NULL::bigint, NULL::bigint, NULL::text, NULL::boolean, NULL::timestamptz, NULL::bigint;
        RETURN;
    END IF;

    IF p_dispositivo IS NOT NULL AND v_disp IS NULL THEN
        RAISE LOG 'econcenter: computador não reconhecido para % em %', v_login, v_estacao;
        INSERT INTO econ.tentativas_login (login, estacao, sucesso, motivo) VALUES (v_login, v_estacao, false, 'dispositivo_invalido');
        RETURN QUERY SELECT 'dispositivo_invalido'::text, NULL::bigint, NULL::bigint, NULL::text, NULL::boolean, NULL::timestamptz, NULL::bigint;
        RETURN;
    END IF;
    IF v_disp IS NULL THEN
        IF length(p_verificador_novo) = 32 AND NOT EXISTS (SELECT 1 FROM econ.dispositivos d WHERE d.verificador = p_verificador_novo) THEN
            INSERT INTO econ.dispositivos (nome_pc, verificador, registrado_por, criado_por)
            VALUES (v_estacao, p_verificador_novo, u.id, u.id) RETURNING id INTO v_disp;
            INSERT INTO econ.auditoria (tabela, registro_id, acao, depois, usuario_id, estacao)
            VALUES ('dispositivos', v_disp::text, 'INSERT', jsonb_build_object('nome_pc', v_estacao, 'registrado_por', u.id), u.id, v_estacao);
        ELSE
            INSERT INTO econ.tentativas_login (login, estacao, sucesso, motivo) VALUES (v_login, v_estacao, false, 'dispositivo_invalido');
            RETURN QUERY SELECT 'dispositivo_invalido'::text, NULL::bigint, NULL::bigint, NULL::text, NULL::boolean, NULL::timestamptz, NULL::bigint;
            RETURN;
        END IF;
    END IF;

    PERFORM econ.falhas_gravar(u.id, v_origem, 0);
    UPDATE econ.dispositivos SET ultimo_uso_em = now() WHERE id = v_disp;
    UPDATE econ.usuarios x SET tentativas_falhas = 0, bloqueado_ate = NULL, ultimo_acesso_em = now() WHERE x.id = u.id;
    UPDATE econ.estacoes SET ultimo_acesso_em = now(), versao_app = coalesce(p_versao_app, versao_app)
     WHERE upper(nome_pc) = upper(v_estacao) RETURNING id INTO v_est;
    IF v_est IS NULL THEN
        INSERT INTO econ.estacoes (nome_pc, ultimo_acesso_em, versao_app) VALUES (v_estacao, now(), p_versao_app) RETURNING id INTO v_est;
    END IF;
    v_token := encode(uuid_send(gen_random_uuid()) || uuid_send(gen_random_uuid()), 'base64');
    INSERT INTO econ.sessoes (usuario_id, estacao_id, token_hash, dispositivo_id)
    VALUES (u.id, v_est, sha256(convert_to(v_token, 'UTF8')), v_disp)
    RETURNING id INTO v_sessao;
    PERFORM econ.vincular_conexao(v_sessao, NULL);
    INSERT INTO econ.tentativas_login (login, estacao, sucesso, motivo)
    VALUES (v_login, v_estacao, true, CASE WHEN u.trocar_senha THEN 'trocar_senha' END);
    RETURN QUERY SELECT 'ok'::text, u.id, v_sessao, v_token, u.trocar_senha, u.senha_alterada_em, v_disp;
END $$;

-- P2-02: a prova trava o computador; revogação em andamento faz a prova esperar (e recusar depois)
CREATE OR REPLACE FUNCTION econ.provar_sessao(p_token text, p_celular bigint, p_prova bytea) RETURNS bigint
LANGUAGE plpgsql SECURITY DEFINER SET search_path = econ, pg_temp AS $$
DECLARE v record; v_desafio bytea := econ.consumir_desafio(); v_usuario bigint; v_ativo boolean;
BEGIN
    SELECT * INTO v FROM econ.sessao_do_codigo(p_token);
    IF v.sessao IS NOT NULL THEN
        SELECT d.ativo INTO v_ativo FROM econ.dispositivos d WHERE d.id = v.dispositivo FOR SHARE;
        IF coalesce(v_ativo, false) AND econ.prova_confere(v.verificador, 'econ-disp|', v_desafio, p_prova)
           AND EXISTS (SELECT 1 FROM econ.sessoes s WHERE s.id = v.sessao AND s.encerrada_em IS NULL) THEN
            IF p_celular IS NULL THEN
                v_usuario := v.usuario;
            ELSE
                SELECT c.usuario_id INTO v_usuario FROM econ.celulares c WHERE c.id = p_celular AND c.ativo AND c.usuario_id = v.usuario;
            END IF;
        END IF;
    END IF;
    PERFORM econ.vincular_conexao(CASE WHEN v_usuario IS NULL THEN NULL ELSE v.sessao END,
                                  CASE WHEN v_usuario IS NULL THEN NULL ELSE p_celular END);
    RETURN v_usuario;
END $$;

-- ---------------------------------------------------------------------
-- P1-02  Identidade: privilegiada (lê as tabelas de sessão sem passar pelo RLS); a marca não é legível pelo app
-- ---------------------------------------------------------------------
CREATE OR REPLACE FUNCTION econ.usuario_atual() RETURNS bigint
LANGUAGE sql STABLE SECURITY DEFINER SET search_path = econ, pg_temp AS $$
    SELECT CASE WHEN c.celular_id IS NULL THEN s.usuario_id ELSE cel.usuario_id END
      FROM econ.conexoes_autenticadas c
      JOIN econ.sessoes s ON s.id = c.sessao_id AND econ.sessao_viva(s.encerrada_em, s.iniciada_em, s.ultimo_sinal_em)
                         AND econ.mesma_maquina(s.endereco)
      JOIN econ.usuarios u ON u.id = s.usuario_id AND u.ativo
      JOIN econ.dispositivos d ON d.id = s.dispositivo_id AND d.ativo
      LEFT JOIN econ.celulares cel ON cel.id = c.celular_id AND cel.ativo AND cel.usuario_id = s.usuario_id
     WHERE c.pid = pg_backend_pid() AND c.inicio = econ.inicio_conexao()
       AND c.marca IS NOT NULL AND c.marca = current_setting('econ.vinculo', true)
       AND (c.celular_id IS NULL OR cel.id IS NOT NULL)
$$;

CREATE FUNCTION econ.tem_sessao() RETURNS boolean LANGUAGE sql STABLE AS $$
    SELECT econ.usuario_atual() IS NOT NULL
$$;

-- ---------------------------------------------------------------------
-- P1-02  RLS em todas as tabelas de econ. Dono e superusuário não passam pelo RLS (funções privilegiadas, Implantador).
-- ---------------------------------------------------------------------
DO $$
DECLARE t record;
BEGIN
    FOR t IN SELECT c.relname FROM pg_class c WHERE c.relnamespace = 'econ'::regnamespace AND c.relkind = 'r' LOOP
        EXECUTE format('ALTER TABLE econ.%I ENABLE ROW LEVEL SECURITY', t.relname);
        IF t.relname = 'versao_banco' THEN
            EXECUTE 'CREATE POLICY p_leitura_livre ON econ.versao_banco FOR SELECT USING (true)';
        ELSIF t.relname = 'configuracoes' THEN
            -- a tela de entrada lê (nome da clínica, logo, política de senha); gravar exige sessão, e seguranca.* exige cfg_users
            EXECUTE 'CREATE POLICY p_leitura_livre ON econ.configuracoes FOR SELECT USING (true)';
            EXECUTE $p$CREATE POLICY p_gravar ON econ.configuracoes FOR INSERT
                       WITH CHECK ((SELECT econ.tem_sessao()) AND (chave NOT LIKE 'seguranca.%' OR econ.usuario_pode((SELECT econ.usuario_atual()), 'cfg_users')))$p$;
            EXECUTE $p$CREATE POLICY p_alterar ON econ.configuracoes FOR UPDATE
                       USING ((SELECT econ.tem_sessao()) AND (chave NOT LIKE 'seguranca.%' OR econ.usuario_pode((SELECT econ.usuario_atual()), 'cfg_users')))
                       WITH CHECK ((SELECT econ.tem_sessao()) AND (chave NOT LIKE 'seguranca.%' OR econ.usuario_pode((SELECT econ.usuario_atual()), 'cfg_users')))$p$;
        ELSE
            EXECUTE format('CREATE POLICY p_sessao ON econ.%I USING ((SELECT econ.tem_sessao())) WITH CHECK ((SELECT econ.tem_sessao()))', t.relname);
        END IF;
    END LOOP;
END $$;

-- ---------------------------------------------------------------------
-- P1-02  Celulares só por funções (cfg_sens = quem autoriza celulares em Integrações)
-- ---------------------------------------------------------------------
CREATE FUNCTION econ.celular_autorizar(p_usuario bigint, p_nome text, p_canal text) RETURNS bigint
LANGUAGE plpgsql SECURITY DEFINER SET search_path = econ, pg_temp AS $$
DECLARE v_quem bigint := econ.usuario_atual(); v_id bigint;
BEGIN
    IF NOT econ.usuario_pode(v_quem, 'cfg_sens') OR EXISTS (SELECT 1 FROM econ.conexoes_autenticadas c
                                                             WHERE c.pid = pg_backend_pid() AND c.celular_id IS NOT NULL) THEN
        RAISE EXCEPTION 'Só quem cuida das integrações autoriza celulares, e pelo computador.' USING ERRCODE = 'insufficient_privilege', HINT = 'ECON-AUT-02';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM econ.usuarios u WHERE u.id = p_usuario AND u.ativo)
       OR length(btrim(coalesce(p_nome, ''))) NOT BETWEEN 1 AND 60 OR coalesce(p_canal, '') !~ '^[0-9a-f]{64}$' THEN
        RAISE EXCEPTION 'Dados do celular inválidos.' USING ERRCODE = 'check_violation', HINT = 'ECON-CEL-01';
    END IF;
    INSERT INTO econ.celulares (usuario_id, nome, token_hash, criado_por) VALUES (p_usuario, btrim(p_nome), p_canal, v_quem) RETURNING id INTO v_id;
    RETURN v_id;
END $$;

-- Desativar não tem volta (para usar de novo, autorize outra vez: token novo)
CREATE FUNCTION econ.celular_desativar(p_id bigint, p_versao integer) RETURNS integer
LANGUAGE plpgsql SECURITY DEFINER SET search_path = econ, pg_temp AS $$
DECLARE v_quem bigint := econ.usuario_atual(); v_nova integer;
BEGIN
    IF NOT (econ.usuario_pode(v_quem, 'cfg_sens') OR EXISTS (SELECT 1 FROM econ.celulares c WHERE c.id = p_id AND c.usuario_id = v_quem)) THEN
        RAISE EXCEPTION 'Só o dono do celular ou quem cuida das integrações pode desativá-lo.' USING ERRCODE = 'insufficient_privilege', HINT = 'ECON-AUT-02';
    END IF;
    UPDATE econ.celulares SET ativo = false WHERE id = p_id AND versao_linha = p_versao RETURNING versao_linha INTO v_nova;
    RETURN v_nova;
END $$;

-- A ponte (no PC do dono) marca o último acesso
CREATE FUNCTION econ.celular_registrar_acesso(p_id bigint) RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path = econ, pg_temp AS $$
BEGIN
    UPDATE econ.celulares SET ultimo_acesso = now()
     WHERE id = p_id AND ativo AND usuario_id = econ.usuario_atual();
END $$;

-- ---------------------------------------------------------------------
-- P2-01  Troca da própria senha com prova da senha atual
-- ---------------------------------------------------------------------
CREATE OR REPLACE FUNCTION econ.resumo_senha_valido(p_hash text) RETURNS boolean LANGUAGE sql IMMUTABLE AS $$
    SELECT coalesce(p_hash ~ '^pbkdf2-sha256-v\$[0-9]{6,7}\$[A-Za-z0-9+/=]{20,}\$[A-Za-z0-9+/=]{44}$'
                    AND split_part(p_hash, '$', 2)::integer BETWEEN 210000 AND 5000000, false)
$$;

DROP FUNCTION econ.trocar_minha_senha(text);
CREATE FUNCTION econ.trocar_minha_senha(p_hash text, p_prova_atual bytea DEFAULT NULL) RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path = econ, pg_temp AS $$
DECLARE v_quem bigint := econ.usuario_atual(); u record; v_sessao_iniciada timestamptz; v_desafio bytea;
BEGIN
    IF v_quem IS NULL OR EXISTS (SELECT 1 FROM econ.conexoes_autenticadas c WHERE c.pid = pg_backend_pid() AND c.celular_id IS NOT NULL) THEN
        RAISE EXCEPTION 'Entre no sistema para trocar a sua senha.' USING ERRCODE = 'insufficient_privilege', HINT = 'ECON-AUT-02';
    END IF;
    IF NOT econ.resumo_senha_valido(p_hash) THEN
        RAISE EXCEPTION 'Formato de senha inválido.' USING ERRCODE = 'check_violation', HINT = 'ECON-AUT-03';
    END IF;
    SELECT * INTO u FROM econ.usuarios WHERE id = v_quem FOR UPDATE;
    SELECT s.iniciada_em INTO v_sessao_iniciada FROM econ.conexoes_autenticadas c JOIN econ.sessoes s ON s.id = c.sessao_id
     WHERE c.pid = pg_backend_pid();
    -- exceção controlada: senha provisória (ou primeira), logo depois de entrar com ela
    IF NOT (u.trocar_senha AND v_sessao_iniciada > now() - interval '15 minutes') THEN
        v_desafio := econ.consumir_desafio();
        IF NOT econ.prova_confere(decode(split_part(u.senha_hash, '$', 4), 'base64'), 'econ-troca|', v_desafio, p_prova_atual) THEN
            RAISE EXCEPTION 'A senha atual não confere.' USING ERRCODE = 'insufficient_privilege', HINT = 'ECON-AUT-04';
        END IF;
    END IF;
    UPDATE econ.usuarios SET senha_hash = p_hash, trocar_senha = false, senha_alterada_em = now() WHERE id = v_quem;
    PERFORM econ.falhas_gravar(v_quem, 0);
END $$;

-- ---------------------------------------------------------------------
-- P3-02  Usuário novo só por função
-- ---------------------------------------------------------------------
CREATE FUNCTION econ.criar_usuario(p_nome text, p_login text, p_hash text, p_perfil bigint) RETURNS bigint
LANGUAGE plpgsql SECURITY DEFINER SET search_path = econ, pg_temp AS $$
DECLARE v_id bigint;
BEGIN
    IF NOT econ.usuario_pode(econ.usuario_atual(), 'cfg_users') THEN
        RAISE EXCEPTION 'Só quem gerencia usuários pode fazer isto.' USING ERRCODE = 'insufficient_privilege', HINT = 'ECON-AUT-02';
    END IF;
    IF NOT econ.resumo_senha_valido(p_hash) THEN
        RAISE EXCEPTION 'Formato de senha inválido.' USING ERRCODE = 'check_violation', HINT = 'ECON-AUT-03';
    END IF;
    INSERT INTO econ.usuarios (nome, login, senha_hash, perfil_id, trocar_senha, senha_alterada_em, criado_por)
    VALUES (btrim(p_nome), btrim(p_login), p_hash, p_perfil, true, now(), econ.usuario_atual())
    RETURNING id INTO v_id;
    RETURN v_id;
END $$;

-- redefinir_senha passa a exigir o piso de voltas (resumo_senha_valido) e zera todas as origens
CREATE OR REPLACE FUNCTION econ.redefinir_senha(p_usuario bigint, p_hash text, p_versao integer) RETURNS integer
LANGUAGE plpgsql SECURITY DEFINER SET search_path = econ, pg_temp AS $$
DECLARE v_nova integer;
BEGIN
    IF NOT econ.usuario_pode(econ.usuario_atual(), 'cfg_users') THEN
        RAISE EXCEPTION 'Só quem gerencia usuários pode criar senha para outra pessoa.' USING ERRCODE = 'insufficient_privilege', HINT = 'ECON-AUT-02';
    END IF;
    IF NOT econ.resumo_senha_valido(p_hash) THEN
        RAISE EXCEPTION 'Formato de senha inválido.' USING ERRCODE = 'check_violation', HINT = 'ECON-AUT-03';
    END IF;
    UPDATE econ.usuarios SET senha_hash = p_hash, trocar_senha = true, tentativas_falhas = 0, bloqueado_ate = NULL,
           senha_alterada_em = now()
     WHERE id = p_usuario AND versao_linha = p_versao
    RETURNING versao_linha INTO v_nova;
    IF v_nova IS NOT NULL THEN PERFORM econ.falhas_gravar(p_usuario, 0); END IF;
    RETURN v_nova;
END $$;

-- ---------------------------------------------------------------------
-- P1-02  Cópia de segurança: papel próprio só de leitura (criado por papeis_e_permissoes.sql); senha guardada aqui
-- ---------------------------------------------------------------------
CREATE TABLE segredo_copia (
    id     integer PRIMARY KEY CHECK (id = 0),
    senha  text NOT NULL
);
INSERT INTO segredo_copia (id, senha)
VALUES (0, replace(replace(encode(uuid_send(gen_random_uuid()) || uuid_send(gen_random_uuid()), 'base64'), '/', '_'), '+', '-'));
CREATE TRIGGER tg_00_bloquear_delete BEFORE DELETE ON segredo_copia FOR EACH ROW EXECUTE FUNCTION econ.tg_bloquear_delete();
CREATE TRIGGER tg_00_bloquear_truncate BEFORE TRUNCATE ON segredo_copia FOR EACH STATEMENT EXECUTE FUNCTION econ.tg_bloquear_truncate();
ALTER TABLE segredo_copia ENABLE ROW LEVEL SECURITY;   -- sem política: só o dono lê

CREATE FUNCTION econ.credencial_copia(OUT usuario text, OUT senha text)
LANGUAGE plpgsql SECURITY DEFINER SET search_path = econ, pg_temp AS $$
BEGIN
    IF econ.usuario_atual() IS NULL OR EXISTS (SELECT 1 FROM econ.conexoes_autenticadas c WHERE c.pid = pg_backend_pid() AND c.celular_id IS NOT NULL) THEN
        RAISE EXCEPTION 'Entre no sistema para fazer a cópia.' USING ERRCODE = 'insufficient_privilege', HINT = 'ECON-AUT-02';
    END IF;
    usuario := 'econcenter_copia';
    senha := (SELECT s.senha FROM econ.segredo_copia s WHERE s.id = 0);
END $$;

INSERT INTO versao_banco (versao, descricao) VALUES (22, 'RLS por sessão provada; limites de bloqueio fixos e seguranca.* só com cfg_users; celulares, usuários e senha só por funções; prova da senha atual; bloqueio por origem; trava na revogação; sequências sem corrida; papel de cópia só leitura.');
