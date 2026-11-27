-- =====================================================================
-- Econcenter — V006 — Fase 2 (Agenda e pacientes)
--   * Médicos que encaminham: situação (parceiro / possível parceiro),
--     telefone (WhatsApp) e e-mail separados do antigo "contato"
--   * Busca de paciente parecido pelo telefone (só os dígitos)
--   * Tempo real também na lista de médicos
-- Só acrescenta: nenhuma coluna é removida, nenhum dado é apagado.
-- =====================================================================
SET search_path = econ, public;

ALTER TABLE medicos
    ADD COLUMN situacao text NOT NULL DEFAULT 'parceiro' CHECK (situacao IN ('parceiro', 'possivel_parceiro')),
    ADD COLUMN telefone text,
    ADD COLUMN email    text;
COMMENT ON COLUMN medicos.contato IS 'Texto livre antigo; desde V006 use telefone e email.';
UPDATE medicos SET telefone = contato WHERE telefone IS NULL AND contato ~ '\d{8,}';
CREATE UNIQUE INDEX ux_medicos_nome ON medicos (econ.sem_acento(nome)) WHERE ativo;

-- Só os dígitos do telefone, para achar "É esta pessoa?" antes de cadastrar de novo
CREATE FUNCTION econ.so_digitos(text) RETURNS text
    LANGUAGE sql IMMUTABLE PARALLEL SAFE STRICT
    AS $$ SELECT regexp_replace($1, '\D', '', 'g') $$;
CREATE INDEX ix_pacientes_telefone_digitos ON pacientes (right(econ.so_digitos(telefone), 8)) WHERE ativo;

-- Agenda do dia/semana: atendimentos ativos por data (inclusive cancelados, para o Desfazer)
CREATE INDEX ix_atendimentos_data_todos ON atendimentos (data_hora);

CREATE TRIGGER tg_95_notificar AFTER INSERT OR UPDATE ON medicos FOR EACH ROW EXECUTE FUNCTION econ.tg_notificar();

INSERT INTO versao_banco (versao, descricao) VALUES (6, 'Fase 2: agenda, pacientes e médicos que encaminham');
