-- =====================================================================
-- Econcenter — V018 — Quarta auditoria hostil (V017), 17/12/2026
-- P0  econ.vincular_conexao era SECURITY DEFINER e o app podia executá-la com o id de QUALQUER sessão: bastava escolher
--     a sessão de um administrador. Agora ela roda com os direitos de quem chama (o app não escreve na tabela) e só as
--     funções que conferem o código da sessão conseguem ligar a conexão. Além disso, papeis_e_permissoes.sql passou a
--     liberar ao app só as funções privilegiadas de uma lista fechada (as demais não dão poder algum: rodam como o app).
-- P0  Celular: a ponte só age como o dono do celular se a sessão do PC for DO PRÓPRIO DONO. Ninguém age como outra
--     pessoa pelo celular dela. (Próximo passo: credencial própria guardada no celular, sem depender do PC.)
-- P1  Sessão vale enquanto o app manda sinal: 15 minutos sem sinal (app fechado, travado ou código esquecido) e o código
--     deixa de valer. Não é saída por inatividade da pessoa: com o app aberto o sinal segue a cada minuto.
--     O sinal só renova a sessão da própria conexão (econ.sinal); o app não altera mais a tabela de sessões.
-- P2  econ.login_parametros não revela mais se um login existe (o salt de login inexistente usa um segredo do servidor).
-- Testada sobre V001–V017 em PostgreSQL 16 (17/12/2026).
-- =====================================================================
SET search_path = econ, public;

-- ---------------------------------------------------------------------
-- P0  Ligar conexão → sessão só depois de conferir o código
-- ---------------------------------------------------------------------
CREATE OR REPLACE FUNCTION econ.vincular_conexao(p_sessao bigint, p_celular bigint) RETURNS void
LANGUAGE plpgsql SECURITY INVOKER SET search_path = econ, pg_temp AS $$
BEGIN
    -- Sem SECURITY DEFINER: chamada direta pelo app falha (ele não escreve em conexoes_autenticadas).
    -- Só as funções que conferem o código (entrar, usar_sessao, usar_sessao_celular, sair) rodam como dono e ligam.
    UPDATE econ.conexoes_autenticadas SET inicio = econ.inicio_conexao(), sessao_id = p_sessao, celular_id = p_celular, vinculada_em = now()
     WHERE pid = pg_backend_pid();
    IF NOT FOUND THEN
        INSERT INTO econ.conexoes_autenticadas (pid, inicio, sessao_id, celular_id) VALUES (pg_backend_pid(), econ.inicio_conexao(), p_sessao, p_celular);
    END IF;
END $$;
ALTER FUNCTION econ.vincular_conexao(bigint, bigint) SECURITY INVOKER;

-- ---------------------------------------------------------------------
-- P1  Sessão viva = sinal recente
-- ---------------------------------------------------------------------
CREATE FUNCTION econ.sessao_viva(p_encerrada timestamptz, p_iniciada timestamptz, p_sinal timestamptz) RETURNS boolean
LANGUAGE sql STABLE AS $$
    SELECT p_encerrada IS NULL AND greatest(p_iniciada, coalesce(p_sinal, p_iniciada)) > now() - interval '15 minutes'
$$;

CREATE OR REPLACE FUNCTION econ.usuario_atual() RETURNS bigint LANGUAGE sql STABLE AS $$
    SELECT CASE WHEN c.celular_id IS NULL THEN s.usuario_id ELSE cel.usuario_id END
      FROM econ.conexoes_autenticadas c
      JOIN econ.sessoes s ON s.id = c.sessao_id AND econ.sessao_viva(s.encerrada_em, s.iniciada_em, s.ultimo_sinal_em)
      LEFT JOIN econ.celulares cel ON cel.id = c.celular_id AND cel.ativo AND cel.usuario_id = s.usuario_id
     WHERE c.pid = pg_backend_pid() AND c.inicio = econ.inicio_conexao()
       AND (c.celular_id IS NULL OR cel.id IS NOT NULL)
$$;

CREATE OR REPLACE FUNCTION econ.usar_sessao(p_token text) RETURNS bigint
LANGUAGE plpgsql SECURITY DEFINER SET search_path = econ, pg_temp AS $$
DECLARE v_sessao bigint; v_usuario bigint;
BEGIN
    IF coalesce(p_token, '') <> '' THEN
        SELECT s.id, s.usuario_id INTO v_sessao, v_usuario
          FROM econ.sessoes s JOIN econ.usuarios u ON u.id = s.usuario_id
         WHERE s.token_hash = sha256(convert_to(p_token, 'UTF8')) AND u.ativo
           AND econ.sessao_viva(s.encerrada_em, s.iniciada_em, s.ultimo_sinal_em);
    END IF;
    PERFORM econ.vincular_conexao(v_sessao, NULL);
    RETURN v_usuario;
END $$;

-- P0  Celular: só o próprio dono, pela sessão dele
CREATE OR REPLACE FUNCTION econ.usar_sessao_celular(p_token text, p_celular bigint) RETURNS bigint
LANGUAGE plpgsql SECURITY DEFINER SET search_path = econ, pg_temp AS $$
DECLARE v_sessao bigint; v_dono_sessao bigint; v_usuario bigint;
BEGIN
    SELECT s.id, s.usuario_id INTO v_sessao, v_dono_sessao
      FROM econ.sessoes s JOIN econ.usuarios u ON u.id = s.usuario_id
     WHERE coalesce(p_token, '') <> '' AND s.token_hash = sha256(convert_to(p_token, 'UTF8')) AND u.ativo
       AND econ.sessao_viva(s.encerrada_em, s.iniciada_em, s.ultimo_sinal_em);
    SELECT c.usuario_id INTO v_usuario
      FROM econ.celulares c
     WHERE v_sessao IS NOT NULL AND c.id = p_celular AND c.ativo AND c.usuario_id = v_dono_sessao;   -- o celular é de quem está no PC
    PERFORM econ.vincular_conexao(CASE WHEN v_usuario IS NULL THEN NULL ELSE v_sessao END,
                                  CASE WHEN v_usuario IS NULL THEN NULL ELSE p_celular END);
    RETURN v_usuario;
END $$;

-- Sinal do app aberto: renova só a sessão ligada a esta conexão
CREATE FUNCTION econ.sinal() RETURNS boolean
LANGUAGE plpgsql SECURITY DEFINER SET search_path = econ, pg_temp AS $$
BEGIN
    UPDATE econ.sessoes s SET ultimo_sinal_em = now()
      FROM econ.conexoes_autenticadas c
     WHERE c.pid = pg_backend_pid() AND c.inicio = econ.inicio_conexao() AND s.id = c.sessao_id
       AND econ.sessao_viva(s.encerrada_em, s.iniciada_em, s.ultimo_sinal_em);
    RETURN FOUND;
END $$;

-- ---------------------------------------------------------------------
-- P2  Login inexistente com salt imprevisível (segredo que o app não lê)
-- ---------------------------------------------------------------------
CREATE TABLE segredo_servidor (
    id      integer PRIMARY KEY CHECK (id = 0),
    valor   bytea NOT NULL
);
INSERT INTO segredo_servidor (id, valor) VALUES (0, uuid_send(gen_random_uuid()) || uuid_send(gen_random_uuid()));
CREATE TRIGGER tg_00_bloquear_delete BEFORE DELETE ON segredo_servidor FOR EACH ROW EXECUTE FUNCTION econ.tg_bloquear_delete();
CREATE TRIGGER tg_00_bloquear_truncate BEFORE TRUNCATE ON segredo_servidor FOR EACH STATEMENT EXECUTE FUNCTION econ.tg_bloquear_truncate();

CREATE OR REPLACE FUNCTION econ.login_parametros(p_login text, OUT iteracoes integer, OUT salt text)
LANGUAGE plpgsql STABLE SECURITY DEFINER SET search_path = econ, pg_temp AS $$
DECLARE v text;
BEGIN
    SELECT senha_hash INTO v FROM econ.usuarios WHERE lower(login) = lower(btrim(p_login));
    IF v LIKE 'pbkdf2-sha256-v$%' THEN
        iteracoes := split_part(v, '$', 2)::integer;
        salt := split_part(v, '$', 3);
    ELSE
        iteracoes := 210000;
        salt := encode(substr(sha256((SELECT valor FROM econ.segredo_servidor WHERE id = 0)
                                     || convert_to(lower(btrim(coalesce(p_login, ''))), 'UTF8')), 1, 16), 'base64');
    END IF;
END $$;

INSERT INTO versao_banco (versao, descricao) VALUES (18, 'Auditoria da V017: ligação de sessão só conferindo o código; funções privilegiadas por lista fechada; celular só do próprio dono; sessão vale com sinal recente; login inexistente não se revela.');
