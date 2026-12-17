-- =====================================================================
-- Econcenter — V019 — Quinta auditoria hostil (V018), 17/12/2026
-- P0  Código de sessão capturado servia em qualquer máquina. Agora a sessão fica presa ao endereço de rede de onde
--     o login foi feito (inet_client_addr): o mesmo código apresentado de outro computador não liga a conexão,
--     não renova o sinal e não dá identidade. Sessões abertas antes desta versão deixam de valer (é só entrar de novo).
-- P1  O app não lê mais senha_hash (usuarios) nem token_hash (sessoes): leitura por coluna em papeis_e_permissoes.sql.
-- Limite declarado: na MESMA máquina, quem já controla o computador (memória do app) consegue o código — isso é
-- comprometimento do próprio PC e se trata com TLS obrigatório (rede) e bloqueio de tela (pessoa ausente).
-- Testada sobre V001–V018 em PostgreSQL 16 (17/12/2026).
-- =====================================================================
SET search_path = econ, public;

ALTER TABLE sessoes ADD COLUMN endereco inet;

CREATE FUNCTION econ.tg_sessao_endereco() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    NEW.endereco := inet_client_addr();   -- de onde veio o login (NULL só em conexão local por socket)
    RETURN NEW;
END $$;
CREATE TRIGGER tg_03_endereco BEFORE INSERT ON sessoes FOR EACH ROW EXECUTE FUNCTION econ.tg_sessao_endereco();

-- A sessão só vale na máquina do login
CREATE FUNCTION econ.mesma_maquina(p_endereco inet) RETURNS boolean LANGUAGE sql STABLE AS $$
    SELECT p_endereco IS NOT DISTINCT FROM inet_client_addr()
$$;

CREATE OR REPLACE FUNCTION econ.usuario_atual() RETURNS bigint LANGUAGE sql STABLE AS $$
    SELECT CASE WHEN c.celular_id IS NULL THEN s.usuario_id ELSE cel.usuario_id END
      FROM econ.conexoes_autenticadas c
      JOIN econ.sessoes s ON s.id = c.sessao_id AND econ.sessao_viva(s.encerrada_em, s.iniciada_em, s.ultimo_sinal_em)
                         AND econ.mesma_maquina(s.endereco)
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
           AND econ.sessao_viva(s.encerrada_em, s.iniciada_em, s.ultimo_sinal_em)
           AND econ.mesma_maquina(s.endereco);
    END IF;
    PERFORM econ.vincular_conexao(v_sessao, NULL);
    RETURN v_usuario;
END $$;

CREATE OR REPLACE FUNCTION econ.usar_sessao_celular(p_token text, p_celular bigint) RETURNS bigint
LANGUAGE plpgsql SECURITY DEFINER SET search_path = econ, pg_temp AS $$
DECLARE v_sessao bigint; v_dono_sessao bigint; v_usuario bigint;
BEGIN
    SELECT s.id, s.usuario_id INTO v_sessao, v_dono_sessao
      FROM econ.sessoes s JOIN econ.usuarios u ON u.id = s.usuario_id
     WHERE coalesce(p_token, '') <> '' AND s.token_hash = sha256(convert_to(p_token, 'UTF8')) AND u.ativo
       AND econ.sessao_viva(s.encerrada_em, s.iniciada_em, s.ultimo_sinal_em)
       AND econ.mesma_maquina(s.endereco);
    SELECT c.usuario_id INTO v_usuario
      FROM econ.celulares c
     WHERE v_sessao IS NOT NULL AND c.id = p_celular AND c.ativo AND c.usuario_id = v_dono_sessao;
    PERFORM econ.vincular_conexao(CASE WHEN v_usuario IS NULL THEN NULL ELSE v_sessao END,
                                  CASE WHEN v_usuario IS NULL THEN NULL ELSE p_celular END);
    RETURN v_usuario;
END $$;

CREATE OR REPLACE FUNCTION econ.sinal() RETURNS boolean
LANGUAGE plpgsql SECURITY DEFINER SET search_path = econ, pg_temp AS $$
BEGIN
    UPDATE econ.sessoes s SET ultimo_sinal_em = now()
      FROM econ.conexoes_autenticadas c
     WHERE c.pid = pg_backend_pid() AND c.inicio = econ.inicio_conexao() AND s.id = c.sessao_id
       AND econ.sessao_viva(s.encerrada_em, s.iniciada_em, s.ultimo_sinal_em)
       AND econ.mesma_maquina(s.endereco);
    RETURN FOUND;
END $$;

INSERT INTO versao_banco (versao, descricao) VALUES (19, 'Sessão presa à máquina do login; o app não lê mais senha_hash nem token_hash.');
