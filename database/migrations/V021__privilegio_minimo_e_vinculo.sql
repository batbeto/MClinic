-- =====================================================================
-- Econcenter — V021 — Sétima auditoria hostil (V020: 4,5), 17/12/2026
-- P0  Desafio de uso único mesmo com ROLLBACK: cada desafio recebe um número de uma sequência da própria conexão;
--     usar o desafio avança a sequência (setval/nextval não voltam com ROLLBACK). Desfazer a transação não devolve
--     o desafio: a mesma resposta não serve uma segunda vez, nem no login nem na prova do computador.
-- P0  Usuários com privilégio mínimo: o app perde o UPDATE geral em usuarios. Pode alterar só nome, login, perfil e
--     ativo (e o trigger ainda exige cfg_users); senha e bloqueio só por funções que conferem quem pede:
--     econ.redefinir_senha (cfg_users: senha provisória + desbloqueio) e econ.trocar_minha_senha (a própria pessoa).
--     O trigger de desbloqueio da V020 foi removido (ninguém zera contador por UPDATE).
-- P1  Conexão devolvida ao pool não carrega identidade: a ligação conexão→sessão guarda uma marca aleatória que
--     também fica numa variável da sessão do PostgreSQL (econ.vinculo). O Npgsql limpa a sessão (DISCARD ALL) ao
--     devolver a conexão ao pool: a marca some e a conexão volta sem ninguém. Toda abertura prova de novo o computador.
-- P1  Revogar o computador encerra na hora as conexões dele (pg_terminate_backend), inclusive transações abertas
--     em REPEATABLE READ que ainda enxergariam o computador ativo.
-- Testada sobre V001–V020 em PostgreSQL 16 (17/12/2026).
-- =====================================================================
SET search_path = econ, public;

-- ---------------------------------------------------------------------
-- 1) Desafio: número por conexão numa sequência (não volta com ROLLBACK)
-- ---------------------------------------------------------------------
ALTER TABLE desafios_conexao ADD COLUMN numero bigint;

CREATE FUNCTION econ.sequencia_desafio() RETURNS regclass
LANGUAGE plpgsql SECURITY INVOKER SET search_path = econ, pg_temp AS $$
-- 4096 sequências no máximo (por faixa de pid, não uma por processo). Duas conexões na mesma faixa só causam uma recusa
-- (o app pede outro desafio); nunca fazem um desafio usado voltar a valer, porque a sequência só sobe.
DECLARE v_nome text := 'desafio_' || (abs(hashtext(pg_backend_pid()::text)) % 4096);
BEGIN
    IF to_regclass('econ_contadores.' || v_nome) IS NULL THEN
        EXECUTE format('CREATE SEQUENCE econ_contadores.%I MINVALUE 0 START 0', v_nome);
    END IF;
    RETURN ('econ_contadores.' || v_nome)::regclass;
END $$;

CREATE OR REPLACE FUNCTION econ.desafio() RETURNS bytea
LANGUAGE plpgsql SECURITY DEFINER SET search_path = econ, pg_temp AS $$
DECLARE
    v   bytea := uuid_send(gen_random_uuid()) || uuid_send(gen_random_uuid());   -- 244 bits do gerador forte do servidor
    v_n bigint := nextval(econ.sequencia_desafio());
BEGIN
    UPDATE econ.desafios_conexao SET inicio = econ.inicio_conexao(), desafio = v, numero = v_n, criado_em = clock_timestamp()
     WHERE pid = pg_backend_pid();
    IF NOT FOUND THEN
        INSERT INTO econ.desafios_conexao (pid, inicio, desafio, numero, criado_em)
        VALUES (pg_backend_pid(), econ.inicio_conexao(), v, v_n, clock_timestamp());
    END IF;
    RETURN v;
END $$;

-- Vale só se for o desafio mais recente desta conexão e ninguém o usou; usar avança a sequência (fica, mesmo com ROLLBACK)
CREATE OR REPLACE FUNCTION econ.consumir_desafio() RETURNS bytea
LANGUAGE plpgsql SECURITY INVOKER SET search_path = econ, pg_temp AS $$
DECLARE v bytea; v_n bigint; v_ultimo bigint; v_seq regclass;
BEGIN
    SELECT desafio, numero INTO v, v_n FROM econ.desafios_conexao
     WHERE pid = pg_backend_pid() AND inicio = econ.inicio_conexao() AND criado_em > clock_timestamp() - interval '2 minutes'
       FOR UPDATE;
    UPDATE econ.desafios_conexao SET desafio = NULL WHERE pid = pg_backend_pid() AND desafio IS NOT NULL;
    IF v IS NULL OR v_n IS NULL THEN RETURN NULL; END IF;
    v_seq := econ.sequencia_desafio();
    EXECUTE format('SELECT last_value FROM %s', v_seq) INTO v_ultimo;
    IF v_ultimo <> v_n THEN RETURN NULL; END IF;   -- já usado (mesmo que desfeito) ou há um desafio mais novo
    PERFORM nextval(v_seq);
    RETURN v;
END $$;

-- ---------------------------------------------------------------------
-- 2) Ligação conexão → sessão com marca na sessão do PostgreSQL (o pool limpa com DISCARD ALL)
-- ---------------------------------------------------------------------
ALTER TABLE conexoes_autenticadas ADD COLUMN marca text;

CREATE OR REPLACE FUNCTION econ.vincular_conexao(p_sessao bigint, p_celular bigint) RETURNS void
LANGUAGE plpgsql SECURITY INVOKER SET search_path = econ, pg_temp AS $$
DECLARE v_marca text := CASE WHEN p_sessao IS NULL THEN NULL ELSE encode(uuid_send(gen_random_uuid()), 'hex') END;
BEGIN
    -- Sem SECURITY DEFINER: chamada direta pelo app falha (ele não escreve em conexoes_autenticadas).
    UPDATE econ.conexoes_autenticadas SET inicio = econ.inicio_conexao(), sessao_id = p_sessao, celular_id = p_celular,
           vinculada_em = now(), marca = v_marca
     WHERE pid = pg_backend_pid();
    IF NOT FOUND THEN
        INSERT INTO econ.conexoes_autenticadas (pid, inicio, sessao_id, celular_id, marca)
        VALUES (pg_backend_pid(), econ.inicio_conexao(), p_sessao, p_celular, v_marca);
    END IF;
    PERFORM set_config('econ.vinculo', coalesce(v_marca, ''), false);
END $$;

CREATE FUNCTION econ.conexao_vinculada() RETURNS boolean LANGUAGE sql STABLE AS $$
    SELECT EXISTS (SELECT 1 FROM econ.conexoes_autenticadas c
                    WHERE c.pid = pg_backend_pid() AND c.inicio = econ.inicio_conexao()
                      AND c.marca IS NOT NULL AND c.marca = current_setting('econ.vinculo', true))
$$;

CREATE OR REPLACE FUNCTION econ.usuario_atual() RETURNS bigint LANGUAGE sql STABLE AS $$
    SELECT CASE WHEN c.celular_id IS NULL THEN s.usuario_id ELSE cel.usuario_id END
      FROM econ.conexoes_autenticadas c
      JOIN econ.sessoes s ON s.id = c.sessao_id AND econ.sessao_viva(s.encerrada_em, s.iniciada_em, s.ultimo_sinal_em)
                         AND econ.mesma_maquina(s.endereco)
      JOIN econ.dispositivos d ON d.id = s.dispositivo_id AND d.ativo
      LEFT JOIN econ.celulares cel ON cel.id = c.celular_id AND cel.ativo AND cel.usuario_id = s.usuario_id
     WHERE c.pid = pg_backend_pid() AND c.inicio = econ.inicio_conexao()
       AND c.marca IS NOT NULL AND c.marca = current_setting('econ.vinculo', true)
       AND (c.celular_id IS NULL OR cel.id IS NOT NULL)
$$;

CREATE OR REPLACE FUNCTION econ.usar_sessao(p_token text, p_celular bigint DEFAULT NULL)
RETURNS TABLE (usuario_id bigint, desafio bytea)
LANGUAGE plpgsql SECURITY DEFINER SET search_path = econ, pg_temp AS $$
DECLARE v record; v_usuario bigint;
BEGIN
    SELECT * INTO v FROM econ.sessao_do_codigo(p_token);
    IF v.sessao IS NOT NULL AND econ.conexao_vinculada() THEN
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

CREATE OR REPLACE FUNCTION econ.sinal() RETURNS boolean
LANGUAGE plpgsql SECURITY DEFINER SET search_path = econ, pg_temp AS $$
BEGIN
    IF NOT econ.conexao_vinculada() THEN RETURN false; END IF;
    UPDATE econ.sessoes s SET ultimo_sinal_em = now()
      FROM econ.conexoes_autenticadas c, econ.dispositivos d
     WHERE c.pid = pg_backend_pid() AND c.inicio = econ.inicio_conexao() AND s.id = c.sessao_id
       AND d.id = s.dispositivo_id AND d.ativo
       AND econ.sessao_viva(s.encerrada_em, s.iniciada_em, s.ultimo_sinal_em)
       AND econ.mesma_maquina(s.endereco);
    RETURN FOUND;
END $$;

CREATE OR REPLACE FUNCTION econ.sair() RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path = econ, pg_temp AS $$
BEGIN
    IF econ.conexao_vinculada() THEN
        UPDATE econ.sessoes SET encerrada_em = now()
         WHERE encerrada_em IS NULL
           AND id = (SELECT sessao_id FROM econ.conexoes_autenticadas WHERE pid = pg_backend_pid() AND inicio = econ.inicio_conexao());
    END IF;
    PERFORM econ.vincular_conexao(NULL, NULL);
END $$;

-- ---------------------------------------------------------------------
-- 3) Revogar o computador derruba as conexões dele na hora
-- ---------------------------------------------------------------------
CREATE OR REPLACE FUNCTION econ.revogar_dispositivo(p_dispositivo bigint) RETURNS boolean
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
    PERFORM pg_terminate_backend(c.pid)
       FROM econ.conexoes_autenticadas c
       JOIN econ.sessoes s ON s.id = c.sessao_id
       JOIN pg_stat_activity a ON a.pid = c.pid AND a.backend_start = c.inicio
      WHERE s.dispositivo_id = p_dispositivo AND c.pid <> pg_backend_pid();
    RETURN true;
END $$;

-- ---------------------------------------------------------------------
-- 4) Senha e bloqueio só por funções que conferem quem pede
-- ---------------------------------------------------------------------
DROP TRIGGER tg_96_desbloqueio ON usuarios;
DROP FUNCTION econ.tg_usuario_desbloqueio();

CREATE FUNCTION econ.resumo_senha_valido(p_hash text) RETURNS boolean LANGUAGE sql IMMUTABLE AS $$
    SELECT coalesce(p_hash ~ '^pbkdf2-sha256-v\$[0-9]{6,7}\$[A-Za-z0-9+/=]{20,}\$[A-Za-z0-9+/=]{44}$'
                    AND split_part(p_hash, '$', 2)::integer BETWEEN 100000 AND 5000000, false)
$$;

-- Administrador (cfg_users): senha provisória, troca obrigatória e desbloqueio. Trava otimista pela versao_linha.
CREATE FUNCTION econ.redefinir_senha(p_usuario bigint, p_hash text, p_versao integer) RETURNS integer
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

-- A própria pessoa, com sessão provada (1º acesso, senha provisória ou vencida)
CREATE FUNCTION econ.trocar_minha_senha(p_hash text) RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path = econ, pg_temp AS $$
DECLARE v_quem bigint := econ.usuario_atual();
BEGIN
    IF v_quem IS NULL OR EXISTS (SELECT 1 FROM econ.conexoes_autenticadas c
                                  WHERE c.pid = pg_backend_pid() AND c.celular_id IS NOT NULL) THEN
        RAISE EXCEPTION 'Entre no sistema para trocar a sua senha.' USING ERRCODE = 'insufficient_privilege', HINT = 'ECON-AUT-02';
    END IF;
    IF NOT econ.resumo_senha_valido(p_hash) THEN
        RAISE EXCEPTION 'Formato de senha inválido.' USING ERRCODE = 'check_violation', HINT = 'ECON-AUT-03';
    END IF;
    UPDATE econ.usuarios SET senha_hash = p_hash, trocar_senha = false, senha_alterada_em = now() WHERE id = v_quem;
END $$;

-- O trigger de proteção continua (defesa em profundidade), sem a exceção "a própria pessoa": senha só pela função acima
CREATE OR REPLACE FUNCTION econ.tg_usuarios_protegidos() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF econ.eh_rotina_do_banco() OR econ.usuario_pode(econ.usuario_atual(), 'cfg_users') THEN RETURN NEW; END IF;
    RAISE EXCEPTION 'Só quem gerencia usuários pode fazer isto.' USING ERRCODE = 'insufficient_privilege', HINT = 'ECON-AUT-02';
END $$;

INSERT INTO versao_banco (versao, descricao) VALUES (21, 'Desafio de uso único mesmo com ROLLBACK; usuarios com privilégio mínimo (senha e desbloqueio só por função); conexão devolvida ao pool sem identidade; revogar derruba as conexões do computador.');
