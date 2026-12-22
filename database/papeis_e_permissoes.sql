-- =====================================================================
-- Econcenter — papéis do banco (rodado pelo Implantador como superusuário)
-- Variáveis psql/Implantador: :senha_app
--
--   econcenter_dono  → dono das tabelas; só o Implantador usa (migrações).
--   econcenter_app   → usuário que o app usa nos computadores da clínica.
--                Pode ler, inserir e alterar. NÃO pode apagar nem mudar estrutura.
-- =====================================================================
DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'econcenter_dono') THEN
        CREATE ROLE econcenter_dono NOLOGIN;
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'econcenter_app') THEN
        CREATE ROLE econcenter_app LOGIN;
    END IF;
END $$;

ALTER ROLE econcenter_app WITH PASSWORD :'senha_app' CONNECTION LIMIT 40;
-- V016: atributos explícitos a cada execução (um papel que já existia com poderes demais é corrigido aqui)
ALTER ROLE econcenter_app  NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS LOGIN;
ALTER ROLE econcenter_dono NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS NOLOGIN;
DO $$
DECLARE r record;
BEGIN
    -- o app não pode ser membro de nenhum papel (nem do dono): nada de SET ROLE
    FOR r IN SELECT g.rolname FROM pg_auth_members m JOIN pg_roles g ON g.oid = m.roleid JOIN pg_roles u ON u.oid = m.member
              WHERE u.rolname = 'econcenter_app'
    LOOP
        EXECUTE format('REVOKE %I FROM econcenter_app', r.rolname);
    END LOOP;
END $$;

ALTER SCHEMA econ OWNER TO econcenter_dono;
DO $$
DECLARE r record;
BEGIN
    FOR r IN SELECT tablename FROM pg_tables WHERE schemaname = 'econ' LOOP
        EXECUTE format('ALTER TABLE econ.%I OWNER TO econcenter_dono', r.tablename);
    END LOOP;
    FOR r IN SELECT sequencename FROM pg_sequences WHERE schemaname = 'econ' LOOP
        EXECUTE format('ALTER SEQUENCE econ.%I OWNER TO econcenter_dono', r.sequencename);
    END LOOP;
    FOR r IN SELECT viewname FROM pg_views WHERE schemaname = 'econ' LOOP
        EXECUTE format('ALTER VIEW econ.%I OWNER TO econcenter_dono', r.viewname);
    END LOOP;
END $$;

REVOKE ALL ON SCHEMA econ FROM PUBLIC;
GRANT USAGE ON SCHEMA econ TO econcenter_app;
GRANT SELECT, INSERT, UPDATE ON ALL TABLES IN SCHEMA econ TO econcenter_app;
REVOKE DELETE, TRUNCATE ON ALL TABLES IN SCHEMA econ FROM econcenter_app;
-- histórico não se altera
REVOKE UPDATE ON econ.auditoria, econ.tentativas_login, econ.versao_banco FROM econcenter_app;
REVOKE INSERT ON econ.versao_banco FROM econcenter_app;
-- versões do laudo são imutáveis (V004): o app só insere
REVOKE UPDATE ON econ.laudo_versoes FROM econcenter_app;
-- V015: a situação do laudo (e quem/quando ficou pronto ou foi assinado) só muda pela função econ.laudo_mudar_situacao,
-- que confere permissão, motivo e registra em laudo_transicoes. O app atualiza só as outras colunas.
DO $$
DECLARE v_colunas text;
BEGIN
    IF to_regprocedure('econ.laudo_mudar_situacao(bigint, text, text, integer)') IS NOT NULL THEN
        REVOKE UPDATE ON econ.laudos FROM econcenter_app;
        SELECT string_agg(quote_ident(column_name), ', ' ORDER BY ordinal_position) INTO v_colunas
          FROM information_schema.columns
         WHERE table_schema = 'econ' AND table_name = 'laudos' AND is_generated = 'NEVER'
           AND column_name NOT IN ('id', 'status', 'pronto_em', 'pronto_por', 'assinado_em', 'assinado_por',
                                   'atendimento_exame_id', 'atendimento_id', 'paciente_id', 'id_publico', 'identidade_travada');
        EXECUTE format('GRANT UPDATE (%s) ON econ.laudos TO econcenter_app', v_colunas);
        REVOKE INSERT, UPDATE ON econ.laudo_transicoes FROM econcenter_app;
        REVOKE INSERT ON econ.integridade_pendencias FROM econcenter_app;
    END IF;
END $$;
-- V017: identidade autenticada. Sessões, ligação conexão→sessão e tentativas de login só pelas funções do banco.
DO $$
DECLARE r record;
BEGIN
    IF to_regclass('econ.conexoes_autenticadas') IS NOT NULL THEN
        REVOKE INSERT, UPDATE ON econ.sessoes, econ.conexoes_autenticadas, econ.tentativas_login, econ.permissoes FROM econcenter_app;
    END IF;
    -- V020: computadores e desafios só pelas funções do banco; o app nem lê os desafios
    IF to_regclass('econ.dispositivos') IS NOT NULL THEN
        REVOKE INSERT, UPDATE ON econ.dispositivos FROM econcenter_app;
        REVOKE ALL ON econ.desafios_conexao FROM econcenter_app;
    END IF;
    -- V020: contadores de erro de senha (sequências que não voltam com ROLLBACK) num schema que o app não enxerga
    IF to_regnamespace('econ_contadores') IS NOT NULL THEN
        ALTER SCHEMA econ_contadores OWNER TO econcenter_dono;
        REVOKE ALL ON SCHEMA econ_contadores FROM PUBLIC;
        FOR r IN SELECT sequencename FROM pg_sequences WHERE schemaname = 'econ_contadores' LOOP
            EXECUTE format('ALTER SEQUENCE econ_contadores.%I OWNER TO econcenter_dono', r.sequencename);
            EXECUTE format('REVOKE ALL ON SEQUENCE econ_contadores.%I FROM PUBLIC, econcenter_app', r.sequencename);
        END LOOP;
    END IF;
    -- toda função SECURITY DEFINER do schema pertence ao dono sem login (nunca ao superusuário)
    FOR r IN SELECT p.oid::regprocedure AS f FROM pg_proc p WHERE p.pronamespace = 'econ'::regnamespace AND p.prosecdef
    LOOP
        EXECUTE format('ALTER FUNCTION %s OWNER TO econcenter_dono', r.f);
    END LOOP;
END $$;
-- V019: o app não lê o resumo das senhas nem o dos códigos de sessão (leitura por coluna, sem essas duas)
-- V020: nem o verificador dos computadores
DO $$
DECLARE v_t text; v_fora text; v_colunas text;
BEGIN
    FOR v_t, v_fora IN SELECT * FROM (VALUES ('usuarios', 'senha_hash'), ('sessoes', 'token_hash'), ('dispositivos', 'verificador'),
                                          ('conexoes_autenticadas', 'marca')) x(t, c)
    LOOP
        CONTINUE WHEN NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = 'econ' AND table_name = v_t AND column_name = v_fora);
        EXECUTE format('REVOKE SELECT ON econ.%I FROM econcenter_app', v_t);
        SELECT string_agg(quote_ident(column_name), ', ' ORDER BY ordinal_position) INTO v_colunas
          FROM information_schema.columns WHERE table_schema = 'econ' AND table_name = v_t AND column_name <> v_fora;
        EXECUTE format('GRANT SELECT (%s) ON econ.%I TO econcenter_app', v_colunas, v_t);
    END LOOP;
END $$;
-- V021: usuarios com privilégio mínimo. Cadastro (nome, login, perfil, ativo) por coluna, ainda exigindo cfg_users no
-- trigger; senha, troca obrigatória, tentativas e bloqueio só por econ.redefinir_senha / econ.trocar_minha_senha.
DO $$
BEGIN
    IF to_regprocedure('econ.redefinir_senha(bigint, text, integer)') IS NOT NULL THEN
        REVOKE INSERT, UPDATE ON econ.usuarios FROM econcenter_app;
        GRANT UPDATE (nome, login, perfil_id, ativo) ON econ.usuarios TO econcenter_app;
        -- V022: usuário novo só por econ.criar_usuario (antes disso, INSERT pelas colunas do cadastro)
        IF to_regprocedure('econ.criar_usuario(text, text, text, bigint)') IS NULL THEN
            GRANT INSERT (nome, login, senha_hash, perfil_id, trocar_senha, senha_alterada_em) ON econ.usuarios TO econcenter_app;
        END IF;
    END IF;
    -- V022: celulares só pelas funções (autorizar, desativar, registrar acesso)
    IF to_regprocedure('econ.celular_autorizar(bigint, text, text)') IS NOT NULL THEN
        REVOKE INSERT, UPDATE ON econ.celulares FROM econcenter_app;
    END IF;
END $$;
-- o dono precisa ver o início da conexão do app (pg_stat_activity) dentro das funções SECURITY DEFINER
GRANT pg_read_all_stats TO econcenter_dono;
-- V021: revogar um computador encerra as conexões dele (pg_terminate_backend só alcança conexões que não são de superusuário)
GRANT pg_signal_backend TO econcenter_dono;
GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA econ TO econcenter_app;
-- V016/V018: nada para PUBLIC; o dono executa tudo (cascatas e funções privilegiadas).
-- O app recebe as funções que rodam com os direitos DELE (não dão poder nenhum) e, das privilegiadas (SECURITY DEFINER),
-- só a lista fechada abaixo. Função privilegiada nova fica de fora até entrar nesta lista.
REVOKE EXECUTE ON ALL FUNCTIONS IN SCHEMA econ FROM PUBLIC, econcenter_app;
GRANT EXECUTE ON ALL FUNCTIONS IN SCHEMA econ TO econcenter_dono;
DO $$
DECLARE
    r record;
    v_lista constant text[] := ARRAY[
        'econ.laudo_mudar_situacao(bigint,text,text,integer)',   -- V015: situação do laudo, confere permissão e motivo
        'econ.login_parametros(text)',                            -- V017: salt e voltas para derivar a chave
        'econ.desafio()',                                         -- V020: desafio de uso único desta conexão
        'econ.entrar(text,bytea,text,text,bigint,bytea,bytea)',   -- V020: desafio e resposta da senha + computador
        'econ.usar_sessao(text,bigint)',                          -- V020: conexão já provada segue; senão, desafio
        'econ.provar_sessao(text,bigint,bytea)',                  -- V020: prova do computador (e celular do próprio dono)
        'econ.revogar_dispositivo(bigint)',                       -- V020: só com cfg_users
        'econ.redefinir_senha(bigint,text,integer)',              -- V021: senha provisória + desbloqueio, só com cfg_users
        'econ.trocar_minha_senha(text,bytea)',                    -- V022: a própria pessoa, com prova da senha atual
        'econ.usuario_atual()',                                   -- V022: identidade da conexão (lê sessões sem passar pelo RLS)
        'econ.criar_usuario(text,text,text,bigint)',              -- V022: só com cfg_users; troca obrigatória
        'econ.celular_autorizar(bigint,text,text)',               -- V022: só com cfg_sens, pelo computador
        'econ.celular_desativar(bigint,integer)',                 -- V022: dono ou cfg_sens; sem reativar
        'econ.celular_registrar_acesso(bigint)',                  -- V022: a ponte do próprio dono
        'econ.credencial_copia()',                                -- V022: senha do papel de cópia, só com sessão provada
        'econ.sair()',                                            -- V017: encerra a sessão desta conexão
        'econ.sinal()'                                            -- V018: app aberto renova a própria sessão
    ];
BEGIN
    FOR r IN SELECT p.oid::regprocedure AS f, p.prosecdef,
                    p.oid IN (SELECT to_regprocedure(x) FROM unnest(v_lista) x) AS na_lista
               FROM pg_proc p WHERE p.pronamespace = 'econ'::regnamespace
    LOOP
        IF NOT r.prosecdef OR r.na_lista THEN
            EXECUTE format('GRANT EXECUTE ON FUNCTION %s TO econcenter_app', r.f);
        END IF;
    END LOOP;
    IF to_regclass('econ.segredo_servidor') IS NOT NULL THEN
        REVOKE ALL ON econ.segredo_servidor FROM econcenter_app;
    END IF;
END $$;

ALTER ROLE econcenter_app SET search_path = econ, public;
ALTER ROLE econcenter_app SET statement_timeout = '60s';
ALTER ROLE econcenter_app SET idle_in_transaction_session_timeout = '5min';

-- =====================================================================
-- V022: papel da cópia de segurança (pg_dump). Só leitura, sem DDL, sem papel herdado, sem BYPASSRLS:
-- o RLS libera leitura a ele (política p_copia) e o pg_dump roda com --enable-row-security.
-- A senha fica em econ.segredo_copia (só o dono lê) e chega ao app por econ.credencial_copia() com sessão provada.
-- =====================================================================
DO $$
DECLARE r record;
BEGIN
    IF to_regclass('econ.segredo_copia') IS NULL THEN RETURN; END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'econcenter_copia') THEN
        CREATE ROLE econcenter_copia LOGIN;
    END IF;
    ALTER ROLE econcenter_copia NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS LOGIN CONNECTION LIMIT 3;
    EXECUTE format('ALTER ROLE econcenter_copia PASSWORD %L', (SELECT senha FROM econ.segredo_copia WHERE id = 0));
    FOR r IN SELECT g.rolname FROM pg_auth_members m JOIN pg_roles g ON g.oid = m.roleid JOIN pg_roles u ON u.oid = m.member
              WHERE u.rolname = 'econcenter_copia'
    LOOP
        EXECUTE format('REVOKE %I FROM econcenter_copia', r.rolname);
    END LOOP;
    GRANT USAGE ON SCHEMA econ TO econcenter_copia;
    REVOKE ALL ON ALL TABLES IN SCHEMA econ FROM econcenter_copia;
    GRANT SELECT ON ALL TABLES IN SCHEMA econ TO econcenter_copia;
    GRANT SELECT ON ALL SEQUENCES IN SCHEMA econ TO econcenter_copia;
    FOR r IN SELECT c.relname FROM pg_class c WHERE c.relnamespace = 'econ'::regnamespace AND c.relkind = 'r' AND c.relrowsecurity
                AND NOT EXISTS (SELECT 1 FROM pg_policy p WHERE p.polrelid = c.oid AND p.polname = 'p_copia')
    LOOP
        EXECUTE format('CREATE POLICY p_copia ON econ.%I FOR SELECT TO econcenter_copia USING (true)', r.relname);
    END LOOP;
END $$;
ALTER ROLE econcenter_app SET row_security = on;