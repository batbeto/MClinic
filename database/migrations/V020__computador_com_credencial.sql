-- =====================================================================
-- Econcenter — V020 — Sexta auditoria hostil (V019: 6,0), 17/12/2026
-- P0  O endereço IP não identifica o computador (NAT, VPN, proxy, socket local). Agora cada instalação do app tem um
--     segredo próprio de 32 bytes, guardado no PC cifrado com DPAPI; o banco guarda só o SHA-256 dele (dispositivos).
--     Toda conexão nova (ou que estava com outra pessoa) responde a um desafio aleatório de uso único, preso àquela
--     conexão, provando a posse do segredo. O código da sessão sozinho não liga conexão nenhuma, nem do mesmo IP.
--     O administrador revoga um computador (econ.revogar_dispositivo) e as sessões dele morrem na hora.
-- P0  A chave PBKDF2 que o app mandava era uma senha reutilizável. Agora o login é por desafio e resposta, no estilo
--     do SCRAM: prova = K xor HMAC(SHA256(K), "econ-login|" + desafio). A resposta capturada não serve de novo
--     (desafio de uso único, preso à conexão) e não revela K a quem não tem o resumo guardado no banco.
-- P1  (achado nosso) Erros de senha dentro de uma transação desfeita (BEGIN … ROLLBACK) não contavam para o bloqueio.
--     O contador de erros agora fica numa sequência por usuário (econ_contadores), que não volta com ROLLBACK, e cada
--     erro vai também para o log do servidor.
-- O IP continua como sinal extra (V019). Sessões abertas antes desta versão deixam de valer: é só entrar de novo.
-- Limites declarados: quem controla o próprio PC (memória do app ou o segredo cifrado com a DPAPI da máquina) age
-- como aquele PC; o cadastro de senha e o registro do computador passam o resumo pela rede uma vez (TLS resolve).
-- Testada sobre V001–V019 em PostgreSQL 16 (17/12/2026).
-- =====================================================================
SET search_path = econ, public;

-- ---------------------------------------------------------------------
-- 1) HMAC-SHA-256 e XOR sem extensão (sha256 é nativo do PostgreSQL 11+)
-- ---------------------------------------------------------------------
CREATE FUNCTION econ.xor_bytes(a bytea, b bytea) RETURNS bytea LANGUAGE plpgsql IMMUTABLE STRICT AS $$
DECLARE r bytea := a;
BEGIN
    IF length(a) <> length(b) THEN RETURN NULL; END IF;
    FOR i IN 0 .. length(a) - 1 LOOP
        r := set_byte(r, i, get_byte(a, i) # get_byte(b, i));
    END LOOP;
    RETURN r;
END $$;

CREATE FUNCTION econ.hmac_sha256(p_chave bytea, p_msg bytea) RETURNS bytea LANGUAGE plpgsql IMMUTABLE STRICT AS $$
DECLARE k bytea := p_chave; ki bytea; ko bytea;
BEGIN
    IF length(k) > 64 THEN k := sha256(k); END IF;
    k := k || decode(repeat('00', 64 - length(k)), 'hex');
    ki := k; ko := k;
    FOR i IN 0 .. 63 LOOP
        ki := set_byte(ki, i, get_byte(k, i) # 54);   -- 0x36
        ko := set_byte(ko, i, get_byte(k, i) # 92);   -- 0x5c
    END LOOP;
    RETURN sha256(ko || sha256(ki || p_msg));
END $$;

-- prova = segredo xor HMAC(verificador, finalidade || desafio); confere se SHA256(segredo recuperado) = verificador
CREATE FUNCTION econ.prova_confere(p_verificador bytea, p_finalidade text, p_desafio bytea, p_prova bytea) RETURNS boolean
LANGUAGE sql IMMUTABLE AS $$
    SELECT coalesce(length(p_verificador) = 32 AND length(p_desafio) = 32 AND length(p_prova) = 32
                    AND sha256(econ.xor_bytes(p_prova, econ.hmac_sha256(p_verificador, convert_to(p_finalidade, 'UTF8') || p_desafio)))
                        = p_verificador, false)
$$;

-- ---------------------------------------------------------------------
-- 2) Desafio de uso único, preso à conexão (pid + início do processo)
-- ---------------------------------------------------------------------
CREATE TABLE desafios_conexao (
    pid        integer PRIMARY KEY,
    inicio     timestamptz NOT NULL,
    desafio    bytea,
    criado_em  timestamptz NOT NULL
);
CREATE TRIGGER tg_00_bloquear_delete BEFORE DELETE ON desafios_conexao FOR EACH ROW EXECUTE FUNCTION econ.tg_bloquear_delete();
CREATE TRIGGER tg_00_bloquear_truncate BEFORE TRUNCATE ON desafios_conexao FOR EACH STATEMENT EXECUTE FUNCTION econ.tg_bloquear_truncate();

CREATE FUNCTION econ.desafio() RETURNS bytea
LANGUAGE plpgsql SECURITY DEFINER SET search_path = econ, pg_temp AS $$
DECLARE v bytea := uuid_send(gen_random_uuid()) || uuid_send(gen_random_uuid());   -- 244 bits do gerador forte do servidor
BEGIN
    UPDATE econ.desafios_conexao SET inicio = econ.inicio_conexao(), desafio = v, criado_em = clock_timestamp()
     WHERE pid = pg_backend_pid();
    IF NOT FOUND THEN
        INSERT INTO econ.desafios_conexao (pid, inicio, desafio, criado_em)
        VALUES (pg_backend_pid(), econ.inicio_conexao(), v, clock_timestamp());
    END IF;
    RETURN v;
END $$;

-- Lê e apaga o desafio desta conexão (vale 2 minutos, uma vez). Só as funções privilegiadas conseguem (o app não lê a tabela).
CREATE FUNCTION econ.consumir_desafio() RETURNS bytea
LANGUAGE plpgsql SECURITY INVOKER SET search_path = econ, pg_temp AS $$
DECLARE v bytea;
BEGIN
    SELECT desafio INTO v FROM econ.desafios_conexao
     WHERE pid = pg_backend_pid() AND inicio = econ.inicio_conexao() AND criado_em > clock_timestamp() - interval '2 minutes'
       FOR UPDATE;
    UPDATE econ.desafios_conexao SET desafio = NULL WHERE pid = pg_backend_pid() AND desafio IS NOT NULL;
    RETURN v;
END $$;

-- ---------------------------------------------------------------------
-- 3) Computadores registrados (credencial por instalação)
-- ---------------------------------------------------------------------
CREATE SEQUENCE seq_dispositivos START WITH 0 MINVALUE 0;
CREATE TABLE dispositivos (
    id              bigint PRIMARY KEY DEFAULT nextval('seq_dispositivos'),
    codigo          text GENERATED ALWAYS AS ('DIS-' || lpad(id::text, 6, '0')) STORED UNIQUE,
    nome_pc         text NOT NULL,                 -- nome do computador (nunca o IP)
    verificador     bytea NOT NULL CHECK (length(verificador) = 32),   -- SHA-256 do segredo; o app não lê
    registrado_por  bigint REFERENCES usuarios (id) ON DELETE RESTRICT,
    ultimo_uso_em   timestamptz,
    ativo           boolean NOT NULL DEFAULT true,
    criado_em       timestamptz NOT NULL DEFAULT now(),
    criado_por      bigint,
    atualizado_em   timestamptz NOT NULL DEFAULT now(),
    atualizado_por  bigint,
    desativado_em   timestamptz,
    desativado_por  bigint,
    versao_linha    integer NOT NULL DEFAULT 1
);
CREATE UNIQUE INDEX uq_dispositivos_verificador ON dispositivos (verificador);   -- segredo novo a cada registro
CREATE TRIGGER tg_00_bloquear_delete BEFORE DELETE ON dispositivos FOR EACH ROW EXECUTE FUNCTION econ.tg_bloquear_delete();
CREATE TRIGGER tg_00_bloquear_truncate BEFORE TRUNCATE ON dispositivos FOR EACH STATEMENT EXECUTE FUNCTION econ.tg_bloquear_truncate();
CREATE TRIGGER tg_10_controle_linha BEFORE INSERT OR UPDATE ON dispositivos FOR EACH ROW EXECUTE FUNCTION econ.tg_controle_linha();
-- sem tg_90_auditoria (levaria o verificador para a auditoria): registro e revogação gravam a auditoria à mão

ALTER TABLE sessoes ADD COLUMN dispositivo_id bigint REFERENCES dispositivos (id) ON DELETE RESTRICT;

-- ---------------------------------------------------------------------
-- 4) Contador de erros de senha que não volta com ROLLBACK
--    Uma sequência por usuário, num schema que o app não enxerga. Valor = segundos(último erro) * 100 + erros seguidos.
-- ---------------------------------------------------------------------
CREATE SCHEMA econ_contadores;

CREATE FUNCTION econ.contador_falhas(p_usuario bigint) RETURNS regclass
LANGUAGE plpgsql SECURITY INVOKER SET search_path = econ, pg_temp AS $$
DECLARE v_nome text := 'falhas_' || p_usuario;
BEGIN
    IF to_regclass('econ_contadores.' || v_nome) IS NULL THEN
        EXECUTE format('CREATE SEQUENCE econ_contadores.%I MINVALUE 0 START 0', v_nome);
    END IF;
    RETURN ('econ_contadores.' || v_nome)::regclass;
END $$;

CREATE FUNCTION econ.falhas_ler(p_usuario bigint, OUT erros integer, OUT ultimo timestamptz)
LANGUAGE plpgsql SECURITY INVOKER SET search_path = econ, pg_temp AS $$
DECLARE v bigint;
BEGIN
    EXECUTE format('SELECT last_value FROM %s', econ.contador_falhas(p_usuario)) INTO v;
    erros := (v % 100)::integer;
    ultimo := CASE WHEN v >= 100 THEN to_timestamp(v / 100) END;
END $$;

CREATE FUNCTION econ.falhas_gravar(p_usuario bigint, p_erros integer) RETURNS void
LANGUAGE plpgsql SECURITY INVOKER SET search_path = econ, pg_temp AS $$
BEGIN
    PERFORM setval(econ.contador_falhas(p_usuario),
                   CASE WHEN p_erros <= 0 THEN 0
                        ELSE extract(epoch FROM clock_timestamp())::bigint * 100 + least(p_erros, 99) END, true);
END $$;

SELECT econ.contador_falhas(id) FROM usuarios;

-- usuário novo já nasce com o contador (criado na transação de quem cadastra, que é confirmada)
CREATE FUNCTION econ.tg_usuario_contador() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = econ, pg_temp AS $$
BEGIN
    PERFORM econ.contador_falhas(NEW.id);
    RETURN NEW;
END $$;
CREATE TRIGGER tg_96_contador AFTER INSERT ON usuarios FOR EACH ROW EXECUTE FUNCTION econ.tg_usuario_contador();

-- desbloqueio pelo administrador (redefinir senha zera tentativas e bloqueio) zera também o contador
CREATE FUNCTION econ.tg_usuario_desbloqueio() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = econ, pg_temp AS $$
BEGIN
    IF NEW.tentativas_falhas = 0 AND NEW.bloqueado_ate IS NULL THEN
        PERFORM econ.falhas_gravar(NEW.id, 0);
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER tg_96_desbloqueio AFTER UPDATE OF tentativas_falhas, bloqueado_ate ON usuarios
    FOR EACH ROW EXECUTE FUNCTION econ.tg_usuario_desbloqueio();

-- ---------------------------------------------------------------------
-- 5) Login por desafio e resposta + computador
-- ---------------------------------------------------------------------
DROP FUNCTION econ.entrar(text, text, text, text);   -- a chave reutilizável deixa de existir

CREATE FUNCTION econ.entrar(p_login text, p_prova bytea, p_estacao text, p_versao_app text,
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
    v_disp     bigint;
    v_erros    integer;
    v_ultimo   timestamptz;
    v_login    text := left(coalesce(btrim(p_login), ''), 100);
    v_estacao  text := left(coalesce(btrim(p_estacao), ''), 100);
    v_desafio  bytea := econ.consumir_desafio();
BEGIN
    v_max := least(greatest(coalesce((SELECT nullif(valor, '')::integer FROM econ.configuracoes WHERE chave = 'seguranca.tentativas_bloqueio'), 5), 1), 50);
    v_min := least(greatest(coalesce((SELECT nullif(valor, '')::integer FROM econ.configuracoes WHERE chave = 'seguranca.bloqueio_minutos'), 15), 1), 1440);

    SELECT * INTO u FROM econ.usuarios x WHERE lower(x.login) = lower(v_login) FOR UPDATE;
    IF NOT FOUND OR NOT u.ativo THEN
        RAISE LOG 'econcenter: login recusado (%) em %', CASE WHEN NOT FOUND THEN 'inexistente' ELSE 'inativo' END, v_estacao;
        INSERT INTO econ.tentativas_login (login, estacao, sucesso, motivo)
        VALUES (v_login, v_estacao, false, CASE WHEN NOT FOUND THEN 'login_inexistente' ELSE 'inativo' END);
        RETURN QUERY SELECT 'invalido'::text, NULL::bigint, NULL::bigint, NULL::text, NULL::boolean, NULL::timestamptz, NULL::bigint;
        RETURN;
    END IF;

    SELECT f.erros, f.ultimo INTO v_erros, v_ultimo FROM econ.falhas_ler(u.id) f;
    IF (v_erros >= v_max AND v_ultimo + make_interval(mins => v_min) > now()) OR u.bloqueado_ate > now() THEN
        RAISE LOG 'econcenter: login bloqueado de % em %', v_login, v_estacao;
        INSERT INTO econ.tentativas_login (login, estacao, sucesso, motivo) VALUES (v_login, v_estacao, false, 'bloqueado');
        RETURN QUERY SELECT 'bloqueado'::text, NULL::bigint, NULL::bigint, NULL::text, NULL::boolean, NULL::timestamptz, NULL::bigint;
        RETURN;
    END IF;
    IF v_erros >= v_max THEN v_erros := 0; END IF;   -- bloqueio vencido: recomeça a contar

    IF v_desafio IS NULL THEN   -- sem desafio válido nesta conexão: não confere nada (e não conta como erro de senha)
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
        PERFORM econ.falhas_gravar(u.id, v_erros);   -- sequência: fica gravado mesmo se a transação for desfeita
        RAISE LOG 'econcenter: senha incorreta para % em % (% seguidas)', v_login, v_estacao, v_erros;
        UPDATE econ.usuarios x SET tentativas_falhas = v_erros,
               bloqueado_ate = CASE WHEN v_erros >= v_max THEN now() + make_interval(mins => v_min) END
         WHERE x.id = u.id;
        INSERT INTO econ.tentativas_login (login, estacao, sucesso, motivo) VALUES (v_login, v_estacao, false, 'senha_incorreta');
        RETURN QUERY SELECT CASE WHEN v_erros >= v_max THEN 'bloqueado' ELSE 'invalido' END,
                            NULL::bigint, NULL::bigint, NULL::text, NULL::boolean, NULL::timestamptz, NULL::bigint;
        RETURN;
    END IF;

    -- o computador: já registrado (prova com o segredo dele) ou novo (registra o verificador mandado agora)
    IF p_dispositivo IS NOT NULL THEN
        SELECT d.id INTO v_disp FROM econ.dispositivos d
         WHERE d.id = p_dispositivo AND d.ativo AND econ.prova_confere(d.verificador, 'econ-disp|', v_desafio, p_prova_dispositivo);
    ELSIF length(p_verificador_novo) = 32 AND NOT EXISTS (SELECT 1 FROM econ.dispositivos d WHERE d.verificador = p_verificador_novo) THEN
        INSERT INTO econ.dispositivos (nome_pc, verificador, registrado_por, criado_por)
        VALUES (v_estacao, p_verificador_novo, u.id, u.id) RETURNING id INTO v_disp;
        INSERT INTO econ.auditoria (tabela, registro_id, acao, depois, usuario_id, estacao)
        VALUES ('dispositivos', v_disp::text, 'INSERT', jsonb_build_object('nome_pc', v_estacao, 'registrado_por', u.id), u.id, v_estacao);
    END IF;
    IF v_disp IS NULL THEN
        RAISE LOG 'econcenter: computador não reconhecido para % em %', v_login, v_estacao;
        INSERT INTO econ.tentativas_login (login, estacao, sucesso, motivo) VALUES (v_login, v_estacao, false, 'dispositivo_invalido');
        RETURN QUERY SELECT 'dispositivo_invalido'::text, NULL::bigint, NULL::bigint, NULL::text, NULL::boolean, NULL::timestamptz, NULL::bigint;
        RETURN;
    END IF;

    PERFORM econ.falhas_gravar(u.id, 0);
    UPDATE econ.dispositivos SET ultimo_uso_em = now() WHERE id = v_disp;
    UPDATE econ.usuarios x SET tentativas_falhas = 0, bloqueado_ate = NULL, ultimo_acesso_em = now() WHERE x.id = u.id;
    UPDATE econ.estacoes SET ultimo_acesso_em = now(), versao_app = coalesce(p_versao_app, versao_app)
     WHERE upper(nome_pc) = upper(v_estacao) RETURNING id INTO v_est;
    IF v_est IS NULL THEN   -- sem ON CONFLICT para não pular números da sequence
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

-- ---------------------------------------------------------------------
-- 6) Ligar a conexão: código da sessão + prova do computador
-- ---------------------------------------------------------------------
DROP FUNCTION econ.usar_sessao(text);
DROP FUNCTION econ.usar_sessao_celular(text, bigint);

-- Sessão válida do código: viva, do mesmo endereço (sinal extra), usuário ativo e computador ativo
CREATE FUNCTION econ.sessao_do_codigo(p_token text, OUT sessao bigint, OUT usuario bigint, OUT dispositivo bigint, OUT verificador bytea)
LANGUAGE sql STABLE SECURITY INVOKER SET search_path = econ, pg_temp AS $$
    SELECT s.id, s.usuario_id, d.id, d.verificador
      FROM econ.sessoes s
      JOIN econ.usuarios u ON u.id = s.usuario_id AND u.ativo
      JOIN econ.dispositivos d ON d.id = s.dispositivo_id AND d.ativo
     WHERE coalesce(p_token, '') <> '' AND s.token_hash = sha256(convert_to(p_token, 'UTF8'))
       AND econ.sessao_viva(s.encerrada_em, s.iniciada_em, s.ultimo_sinal_em) AND econ.mesma_maquina(s.endereco)
$$;

-- Passo 1, a cada conexão aberta: se ESTA conexão já provou o computador desta sessão (e do mesmo celular), segue.
-- Senão desliga a conexão e devolve um desafio novo (mesma resposta para código válido ou inválido).
CREATE FUNCTION econ.usar_sessao(p_token text, p_celular bigint DEFAULT NULL)
RETURNS TABLE (usuario_id bigint, desafio bytea)
LANGUAGE plpgsql SECURITY DEFINER SET search_path = econ, pg_temp AS $$
DECLARE v record; v_usuario bigint;
BEGIN
    SELECT * INTO v FROM econ.sessao_do_codigo(p_token);
    IF v.sessao IS NOT NULL THEN
        SELECT CASE WHEN p_celular IS NULL THEN v.usuario ELSE cel.usuario_id END INTO v_usuario
          FROM econ.conexoes_autenticadas c
          LEFT JOIN econ.celulares cel ON cel.id = p_celular AND cel.ativo AND cel.usuario_id = v.usuario
         WHERE c.pid = pg_backend_pid() AND c.inicio = econ.inicio_conexao()
           AND c.sessao_id = v.sessao AND c.celular_id IS NOT DISTINCT FROM p_celular;
    END IF;
    IF v_usuario IS NOT NULL THEN
        RETURN QUERY SELECT v_usuario, NULL::bytea;
        RETURN;
    END IF;
    PERFORM econ.vincular_conexao(NULL, NULL);
    RETURN QUERY SELECT NULL::bigint, econ.desafio();
END $$;

-- Passo 2: prova = segredo do computador xor HMAC(verificador, "econ-disp|" + desafio desta conexão)
CREATE FUNCTION econ.provar_sessao(p_token text, p_celular bigint, p_prova bytea) RETURNS bigint
LANGUAGE plpgsql SECURITY DEFINER SET search_path = econ, pg_temp AS $$
DECLARE v record; v_desafio bytea := econ.consumir_desafio(); v_usuario bigint;
BEGIN
    SELECT * INTO v FROM econ.sessao_do_codigo(p_token);
    IF v.sessao IS NOT NULL AND econ.prova_confere(v.verificador, 'econ-disp|', v_desafio, p_prova) THEN
        IF p_celular IS NULL THEN
            v_usuario := v.usuario;
        ELSE   -- celular só do próprio dono da sessão do PC (V018)
            SELECT c.usuario_id INTO v_usuario FROM econ.celulares c WHERE c.id = p_celular AND c.ativo AND c.usuario_id = v.usuario;
        END IF;
    END IF;
    PERFORM econ.vincular_conexao(CASE WHEN v_usuario IS NULL THEN NULL ELSE v.sessao END,
                                  CASE WHEN v_usuario IS NULL THEN NULL ELSE p_celular END);
    RETURN v_usuario;
END $$;

CREATE OR REPLACE FUNCTION econ.usuario_atual() RETURNS bigint LANGUAGE sql STABLE AS $$
    SELECT CASE WHEN c.celular_id IS NULL THEN s.usuario_id ELSE cel.usuario_id END
      FROM econ.conexoes_autenticadas c
      JOIN econ.sessoes s ON s.id = c.sessao_id AND econ.sessao_viva(s.encerrada_em, s.iniciada_em, s.ultimo_sinal_em)
                         AND econ.mesma_maquina(s.endereco)
      JOIN econ.dispositivos d ON d.id = s.dispositivo_id AND d.ativo
      LEFT JOIN econ.celulares cel ON cel.id = c.celular_id AND cel.ativo AND cel.usuario_id = s.usuario_id
     WHERE c.pid = pg_backend_pid() AND c.inicio = econ.inicio_conexao()
       AND (c.celular_id IS NULL OR cel.id IS NOT NULL)
$$;

CREATE OR REPLACE FUNCTION econ.sinal() RETURNS boolean
LANGUAGE plpgsql SECURITY DEFINER SET search_path = econ, pg_temp AS $$
BEGIN
    UPDATE econ.sessoes s SET ultimo_sinal_em = now()
      FROM econ.conexoes_autenticadas c, econ.dispositivos d
     WHERE c.pid = pg_backend_pid() AND c.inicio = econ.inicio_conexao() AND s.id = c.sessao_id
       AND d.id = s.dispositivo_id AND d.ativo
       AND econ.sessao_viva(s.encerrada_em, s.iniciada_em, s.ultimo_sinal_em)
       AND econ.mesma_maquina(s.endereco);
    RETURN FOUND;
END $$;

-- ---------------------------------------------------------------------
-- 7) Revogar um computador (cfg_users): as sessões dele acabam na hora; não se reativa (registra-se de novo)
-- ---------------------------------------------------------------------
CREATE FUNCTION econ.revogar_dispositivo(p_dispositivo bigint) RETURNS boolean
LANGUAGE plpgsql SECURITY DEFINER SET search_path = econ, pg_temp AS $$
DECLARE v_quem bigint := econ.usuario_atual();
BEGIN
    IF NOT econ.usuario_pode(v_quem, 'cfg_users') THEN
        RAISE EXCEPTION 'Só quem gerencia usuários pode revogar um computador.' USING ERRCODE = 'insufficient_privilege', HINT = 'ECON-AUT-02';
    END IF;
    UPDATE econ.dispositivos SET ativo = false WHERE id = p_dispositivo AND ativo;
    IF NOT FOUND THEN RETURN false; END IF;
    UPDATE econ.sessoes SET encerrada_em = now() WHERE dispositivo_id = p_dispositivo AND encerrada_em IS NULL;
    INSERT INTO econ.auditoria (tabela, registro_id, acao, usuario_id, estacao)
    VALUES ('dispositivos', p_dispositivo::text, 'DESATIVAR', v_quem, econ.estacao_atual());
    RETURN true;
END $$;

INSERT INTO versao_banco (versao, descricao) VALUES (20, 'Credencial por computador com desafio de uso único a cada conexão; login por desafio e resposta (sem chave reutilizável); revogação de computador; contador de erros de senha que não volta com ROLLBACK.');
