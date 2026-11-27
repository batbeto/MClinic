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
GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA econ TO econcenter_app;
GRANT EXECUTE ON ALL FUNCTIONS IN SCHEMA econ TO econcenter_app;

ALTER ROLE econcenter_app SET search_path = econ, public;
ALTER ROLE econcenter_app SET statement_timeout = '60s';
ALTER ROLE econcenter_app SET idle_in_transaction_session_timeout = '5min';
