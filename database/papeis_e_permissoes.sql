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
        GRANT UPDATE (ultimo_sinal_em) ON econ.sessoes TO econcenter_app;
    END IF;
    -- toda função SECURITY DEFINER do schema pertence ao dono sem login (nunca ao superusuário)
    FOR r IN SELECT p.oid::regprocedure AS f FROM pg_proc p WHERE p.pronamespace = 'econ'::regnamespace AND p.prosecdef
    LOOP
        EXECUTE format('ALTER FUNCTION %s OWNER TO econcenter_dono', r.f);
    END LOOP;
END $$;
-- o dono precisa ver o início da conexão do app (pg_stat_activity) dentro das funções SECURITY DEFINER
GRANT pg_read_all_stats TO econcenter_dono;
GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA econ TO econcenter_app;
-- V016: funções do schema só para o app (nada para PUBLIC)
REVOKE EXECUTE ON ALL FUNCTIONS IN SCHEMA econ FROM PUBLIC;
GRANT EXECUTE ON ALL FUNCTIONS IN SCHEMA econ TO econcenter_app, econcenter_dono;   -- o dono roda cascatas e a função de situação

ALTER ROLE econcenter_app SET search_path = econ, public;
ALTER ROLE econcenter_app SET statement_timeout = '60s';
ALTER ROLE econcenter_app SET idle_in_transaction_session_timeout = '5min';
