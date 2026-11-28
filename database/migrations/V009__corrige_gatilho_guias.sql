-- =====================================================================
-- V009 — Correção do gatilho das guias (V008)
--   O CASE da V008 lia NEW.atendimento_id também na tabela atendimentos, que não tem essa coluna,
--   e o PostgreSQL recusava marcar atendimento. Agora cada tabela lê só o próprio campo.
-- =====================================================================
SET search_path = econ, public;

CREATE OR REPLACE FUNCTION econ.tg_guias_do_atendimento() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_TABLE_NAME = 'atendimentos' THEN
        PERFORM econ.guias_sincronizar(NEW.id);
    ELSE
        PERFORM econ.guias_sincronizar(NEW.atendimento_id);
    END IF;
    RETURN NEW;
END $$;

INSERT INTO versao_banco (versao, descricao)
VALUES (9, 'Correção do gatilho das guias (marcar atendimento por convênio)');
