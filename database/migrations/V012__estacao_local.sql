-- =====================================================================
-- V012 — Instalador do Cliente: onde fica cada computador (Recepção, Sala de exame, Laudo, Administração)
-- =====================================================================
SET search_path = econ, public;

ALTER TABLE estacoes ADD COLUMN local text CHECK (local IS NULL OR length(btrim(local)) BETWEEN 1 AND 40);

INSERT INTO versao_banco (versao, descricao)
VALUES (12, 'Instalador do Cliente: local de cada computador');
