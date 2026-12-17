-- =====================================================================
-- Econcenter — V017 — Identidade autenticada no banco (terceira auditoria hostil, 17/12/2026)
-- Antes: o banco acreditava no econ.usuario_id que o app informava; quem tivesse a senha do econcenter_app podia
-- se declarar qualquer usuário. Agora:
--   • a senha da pessoa é conferida DENTRO do banco (econ.entrar). O app deriva a chave PBKDF2 (210 mil voltas) e
--     manda só a chave; o banco guarda apenas o SHA-256 dessa chave, então ler a tabela não permite entrar;
--   • o banco devolve um código de sessão aleatório; o app apresenta o código ao abrir cada conexão (econ.usar_sessao);
--   • econ.usuario_atual() passa a vir SÓ dessa ligação conexão→sessão (o GUC econ.usuario_id não vale mais nada);
--   • cadastro de usuários, perfis e permissões só com sessão de quem tem cfg_users (ou a própria senha, pelo dono dela);
--   • tentativas e bloqueio após N erros ficam no banco (o app não consegue zerar o contador).
-- Celular: a ponte usa a sessão do PC e o celular pareado (econ.usar_sessao_celular); o registro sai em nome do
-- dono do celular. Limite declarado: quem tem uma sessão válida no PC da ponte e a senha do banco pode agir como o
-- dono de um celular ativo; fechar isso exige sessão própria emitida para cada celular (próximo passo).
-- Testada sobre V001–V016 em PostgreSQL 16 (17/12/2026).
-- =====================================================================
SET search_path = econ, public;

-- ---------------------------------------------------------------------
-- 1) Senhas que o banco consegue conferir: pbkdf2-sha256-v$iteracoes$salt$SHA256(chave)
-- ---------------------------------------------------------------------
UPDATE usuarios
   SET senha_hash = 'pbkdf2-sha256-v$' || split_part(senha_hash, '$', 2) || '$' || split_part(senha_hash, '$', 3) || '$'
                    || encode(sha256(decode(split_part(senha_hash, '$', 4), 'base64')), 'base64')
 WHERE senha_hash LIKE 'pbkdf2-sha256$%';

-- ---------------------------------------------------------------------
-- 2) Sessões com código e ligação conexão → sessão
-- ---------------------------------------------------------------------
ALTER TABLE sessoes ADD COLUMN IF NOT EXISTS token_hash bytea, ADD COLUMN IF NOT EXISTS ultimo_sinal_em timestamptz;
CREATE UNIQUE INDEX uq_sessoes_token ON sessoes (token_hash) WHERE token_hash IS NOT NULL;

-- Uma linha por processo do PostgreSQL (pid). "inicio" separa um processo novo que herdou o mesmo pid.
CREATE TABLE conexoes_autenticadas (
    pid           integer PRIMARY KEY,
    inicio        timestamptz NOT NULL,
    sessao_id     bigint REFERENCES sessoes (id) ON DELETE RESTRICT,
    celular_id    bigint REFERENCES celulares (id) ON DELETE RESTRICT,
    vinculada_em  timestamptz NOT NULL DEFAULT now()
);

CREATE FUNCTION econ.inicio_conexao() RETURNS timestamptz LANGUAGE sql STABLE AS $$
    SELECT backend_start FROM pg_stat_activity WHERE pid = pg_backend_pid()
$$;

-- Quem está nesta conexão: só pela sessão autenticada (nunca pelo GUC que o app define)
CREATE OR REPLACE FUNCTION econ.usuario_atual() RETURNS bigint LANGUAGE sql STABLE AS $$
    SELECT CASE WHEN c.celular_id IS NULL THEN s.usuario_id ELSE cel.usuario_id END
      FROM econ.conexoes_autenticadas c
      JOIN econ.sessoes s ON s.id = c.sessao_id AND s.encerrada_em IS NULL
      LEFT JOIN econ.celulares cel ON cel.id = c.celular_id AND cel.ativo
     WHERE c.pid = pg_backend_pid() AND c.inicio = econ.inicio_conexao()
       AND (c.celular_id IS NULL OR cel.id IS NOT NULL)
$$;

CREATE FUNCTION econ.vincular_conexao(p_sessao bigint, p_celular bigint) RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path = econ, pg_temp AS $$
BEGIN
    UPDATE econ.conexoes_autenticadas SET inicio = econ.inicio_conexao(), sessao_id = p_sessao, celular_id = p_celular, vinculada_em = now()
     WHERE pid = pg_backend_pid();
    IF NOT FOUND THEN
        INSERT INTO econ.conexoes_autenticadas (pid, inicio, sessao_id, celular_id) VALUES (pg_backend_pid(), econ.inicio_conexao(), p_sessao, p_celular);
    END IF;
END $$;

-- Salt e voltas para o app derivar a chave. Login que não existe recebe um salt fixo calculado (não revela se existe).
CREATE FUNCTION econ.login_parametros(p_login text, OUT iteracoes integer, OUT salt text)
LANGUAGE plpgsql STABLE SECURITY DEFINER SET search_path = econ, pg_temp AS $$
DECLARE v text;
BEGIN
    SELECT senha_hash INTO v FROM econ.usuarios WHERE lower(login) = lower(btrim(p_login));
    IF v LIKE 'pbkdf2-sha256-v$%' THEN
        iteracoes := split_part(v, '$', 2)::integer;
        salt := split_part(v, '$', 3);
    ELSE
        iteracoes := 210000;
        salt := encode(substr(sha256(convert_to('econcenter:' || lower(btrim(coalesce(p_login, ''))), 'UTF8')), 1, 16), 'base64');
    END IF;
END $$;

CREATE FUNCTION econ.entrar(p_login text, p_chave text, p_estacao text, p_versao_app text DEFAULT NULL)
RETURNS TABLE (resultado text, usuario_id bigint, sessao_id bigint, token text, trocar_senha boolean, senha_alterada_em timestamptz)
LANGUAGE plpgsql SECURITY DEFINER SET search_path = econ, pg_temp AS $$
DECLARE
    u        record;
    v_max    integer;
    v_min    integer;
    v_ok     boolean := false;
    v_est    bigint;
    v_sessao bigint;
    v_token  text;
    v_login  text := left(coalesce(btrim(p_login), ''), 100);
BEGIN
    v_max := least(greatest(coalesce((SELECT nullif(valor, '')::integer FROM econ.configuracoes WHERE chave = 'seguranca.tentativas_bloqueio'), 5), 1), 50);
    v_min := least(greatest(coalesce((SELECT nullif(valor, '')::integer FROM econ.configuracoes WHERE chave = 'seguranca.bloqueio_minutos'), 15), 1), 1440);

    SELECT * INTO u FROM econ.usuarios x WHERE lower(x.login) = lower(v_login) FOR UPDATE;
    IF NOT FOUND OR NOT u.ativo THEN
        INSERT INTO econ.tentativas_login (login, estacao, sucesso, motivo)
        VALUES (v_login, p_estacao, false, CASE WHEN NOT FOUND THEN 'login_inexistente' ELSE 'inativo' END);
        RETURN QUERY SELECT 'invalido'::text, NULL::bigint, NULL::bigint, NULL::text, NULL::boolean, NULL::timestamptz;
        RETURN;
    END IF;
    IF u.bloqueado_ate > now() THEN
        INSERT INTO econ.tentativas_login (login, estacao, sucesso, motivo) VALUES (v_login, p_estacao, false, 'bloqueado');
        RETURN QUERY SELECT 'bloqueado'::text, NULL::bigint, NULL::bigint, NULL::text, NULL::boolean, NULL::timestamptz;
        RETURN;
    END IF;

    BEGIN
        v_ok := u.senha_hash LIKE 'pbkdf2-sha256-v$%'
                AND sha256(decode(p_chave, 'base64')) = decode(split_part(u.senha_hash, '$', 4), 'base64');
    EXCEPTION WHEN OTHERS THEN
        v_ok := false;
    END;

    IF NOT v_ok THEN
        UPDATE econ.usuarios x SET tentativas_falhas = x.tentativas_falhas + 1,
               bloqueado_ate = CASE WHEN x.tentativas_falhas + 1 >= v_max THEN now() + make_interval(mins => v_min) END
         WHERE x.id = u.id;
        INSERT INTO econ.tentativas_login (login, estacao, sucesso, motivo) VALUES (v_login, p_estacao, false, 'senha_incorreta');
        RETURN QUERY SELECT CASE WHEN u.tentativas_falhas + 1 >= v_max THEN 'bloqueado' ELSE 'invalido' END,
                            NULL::bigint, NULL::bigint, NULL::text, NULL::boolean, NULL::timestamptz;
        RETURN;
    END IF;

    UPDATE econ.usuarios x SET tentativas_falhas = 0, bloqueado_ate = NULL, ultimo_acesso_em = now() WHERE x.id = u.id;
    UPDATE econ.estacoes SET ultimo_acesso_em = now(), versao_app = coalesce(p_versao_app, versao_app)
     WHERE upper(nome_pc) = upper(p_estacao) RETURNING id INTO v_est;
    IF v_est IS NULL THEN   -- sem ON CONFLICT para não pular números da sequence
        INSERT INTO econ.estacoes (nome_pc, ultimo_acesso_em, versao_app) VALUES (p_estacao, now(), p_versao_app) RETURNING id INTO v_est;
    END IF;
    v_token := encode(uuid_send(gen_random_uuid()) || uuid_send(gen_random_uuid()), 'base64');
    INSERT INTO econ.sessoes (usuario_id, estacao_id, token_hash) VALUES (u.id, v_est, sha256(convert_to(v_token, 'UTF8')))
    RETURNING id INTO v_sessao;
    PERFORM econ.vincular_conexao(v_sessao, NULL);
    INSERT INTO econ.tentativas_login (login, estacao, sucesso, motivo)
    VALUES (v_login, p_estacao, true, CASE WHEN u.trocar_senha THEN 'trocar_senha' END);
    RETURN QUERY SELECT 'ok'::text, u.id, v_sessao, v_token, u.trocar_senha, u.senha_alterada_em;
END $$;

-- Liga esta conexão à sessão do código. Código vazio desliga. Código inválido desliga e devolve NULL.
CREATE FUNCTION econ.usar_sessao(p_token text) RETURNS bigint
LANGUAGE plpgsql SECURITY DEFINER SET search_path = econ, pg_temp AS $$
DECLARE v_sessao bigint; v_usuario bigint;
BEGIN
    IF coalesce(p_token, '') <> '' THEN
        SELECT s.id, s.usuario_id INTO v_sessao, v_usuario
          FROM econ.sessoes s JOIN econ.usuarios u ON u.id = s.usuario_id
         WHERE s.token_hash = sha256(convert_to(p_token, 'UTF8')) AND s.encerrada_em IS NULL AND u.ativo;
    END IF;
    PERFORM econ.vincular_conexao(v_sessao, NULL);
    RETURN v_usuario;
END $$;

-- Ponte do celular: sessão do PC válida + celular ativo; a conexão passa a agir como o dono do celular.
CREATE FUNCTION econ.usar_sessao_celular(p_token text, p_celular bigint) RETURNS bigint
LANGUAGE plpgsql SECURITY DEFINER SET search_path = econ, pg_temp AS $$
DECLARE v_sessao bigint; v_usuario bigint;
BEGIN
    SELECT s.id INTO v_sessao
      FROM econ.sessoes s JOIN econ.usuarios u ON u.id = s.usuario_id
     WHERE coalesce(p_token, '') <> '' AND s.token_hash = sha256(convert_to(p_token, 'UTF8')) AND s.encerrada_em IS NULL AND u.ativo;
    SELECT c.usuario_id INTO v_usuario
      FROM econ.celulares c JOIN econ.usuarios u ON u.id = c.usuario_id
     WHERE v_sessao IS NOT NULL AND c.id = p_celular AND c.ativo AND u.ativo;
    PERFORM econ.vincular_conexao(CASE WHEN v_usuario IS NULL THEN NULL ELSE v_sessao END,
                                  CASE WHEN v_usuario IS NULL THEN NULL ELSE p_celular END);
    RETURN v_usuario;
END $$;

CREATE FUNCTION econ.sair() RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path = econ, pg_temp AS $$
BEGIN
    UPDATE econ.sessoes SET encerrada_em = now()
     WHERE encerrada_em IS NULL
       AND id = (SELECT sessao_id FROM econ.conexoes_autenticadas WHERE pid = pg_backend_pid() AND inicio = econ.inicio_conexao());
    PERFORM econ.vincular_conexao(NULL, NULL);
END $$;

-- ---------------------------------------------------------------------
-- 3) Usuários, perfis e permissões só com sessão de quem gerencia usuários
-- ---------------------------------------------------------------------
CREATE FUNCTION econ.eh_rotina_do_banco() RETURNS boolean LANGUAGE sql STABLE AS $$
    SELECT current_user = 'econcenter_dono' OR coalesce((SELECT rolsuper FROM pg_roles WHERE rolname = current_user), false)
$$;

CREATE FUNCTION econ.tg_usuarios_protegidos() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE v_quem bigint;
BEGIN
    IF econ.eh_rotina_do_banco() THEN RETURN NEW; END IF;
    v_quem := econ.usuario_atual();
    IF econ.usuario_pode(v_quem, 'cfg_users') THEN RETURN NEW; END IF;
    -- a própria pessoa troca a própria senha (e nada que dê poder)
    IF TG_OP = 'UPDATE' AND NEW.id = v_quem
       AND (NEW.login, NEW.perfil_id, NEW.ativo, NEW.bloqueado_ate, NEW.tentativas_falhas)
           IS NOT DISTINCT FROM (OLD.login, OLD.perfil_id, OLD.ativo, OLD.bloqueado_ate, OLD.tentativas_falhas) THEN
        RETURN NEW;
    END IF;
    RAISE EXCEPTION 'Só quem gerencia usuários pode fazer isto.' USING ERRCODE = 'insufficient_privilege', HINT = 'ECON-AUT-02';
END $$;
CREATE TRIGGER tg_04_protegido BEFORE INSERT OR UPDATE ON usuarios FOR EACH ROW EXECUTE FUNCTION econ.tg_usuarios_protegidos();

CREATE FUNCTION econ.tg_perfis_protegidos() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF econ.eh_rotina_do_banco() OR econ.usuario_pode(econ.usuario_atual(), 'cfg_users') THEN RETURN NEW; END IF;
    RAISE EXCEPTION 'Só quem gerencia usuários pode mudar perfis e permissões.' USING ERRCODE = 'insufficient_privilege', HINT = 'ECON-AUT-02';
END $$;
CREATE TRIGGER tg_04_protegido BEFORE INSERT OR UPDATE ON perfis FOR EACH ROW EXECUTE FUNCTION econ.tg_perfis_protegidos();
CREATE TRIGGER tg_04_protegido BEFORE INSERT OR UPDATE ON perfil_permissoes FOR EACH ROW EXECUTE FUNCTION econ.tg_perfis_protegidos();

INSERT INTO versao_banco (versao, descricao) VALUES (17, 'Identidade autenticada no banco: senha conferida pelo banco, código de sessão por conexão, usuario_atual só da sessão; usuários e permissões só com cfg_users.');
