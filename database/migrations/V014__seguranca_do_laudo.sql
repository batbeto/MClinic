-- =====================================================================
-- Econcenter — V014 — Segurança do laudo (Fase 1, parte A do plano "nota 9+")
-- Plano: aba "Plano para nota 9+" do relatório antes × depois (17/12/2026).
-- O que este script garante no BANCO, sem depender da tela:
--   1) Cadeia paciente → atendimento → exame → laudo: o banco recusa ligar o exame de um paciente
--      ao atendimento de outro (chaves estrangeiras compostas). Identificador público aleatório no laudo.
--   2) Linhas e estruturas sempre do mesmo laudo (e as sugestões da Marina também).
--   3) Ciclo do laudo: só as mudanças de situação previstas; o resto é recusado (ECON-LAU-02).
--   4) Laudo fora de "rascunho" não muda de conteúdo (ECON-LAU-04); para mudar, reabre (retifica).
--   5) Depois que o laudo sai do rascunho, o paciente do atendimento e o exame não podem ser trocados (ECON-LAU-03).
-- Testada sobre V001–V013 em PostgreSQL 16 (17/12/2026).
-- =====================================================================
SET search_path = econ, public;

-- ---------------------------------------------------------------------
-- 1) Cadeia paciente → atendimento → exame → laudo
-- ---------------------------------------------------------------------
ALTER TABLE atendimentos ADD CONSTRAINT uq_atendimentos_id_paciente UNIQUE (id, paciente_id);

ALTER TABLE atendimento_exames ADD COLUMN paciente_id bigint;
UPDATE atendimento_exames ae SET paciente_id = a.paciente_id FROM atendimentos a WHERE a.id = ae.atendimento_id;
ALTER TABLE atendimento_exames ALTER COLUMN paciente_id SET NOT NULL;
ALTER TABLE atendimento_exames ADD CONSTRAINT fk_atendimento_exames_cadeia
    FOREIGN KEY (atendimento_id, paciente_id) REFERENCES atendimentos (id, paciente_id) ON DELETE RESTRICT ON UPDATE CASCADE;
ALTER TABLE atendimento_exames ADD CONSTRAINT uq_atendimento_exames_cadeia UNIQUE (id, atendimento_id, paciente_id);

ALTER TABLE laudos ADD COLUMN atendimento_id bigint, ADD COLUMN paciente_id bigint;
UPDATE laudos l SET atendimento_id = ae.atendimento_id, paciente_id = ae.paciente_id
  FROM atendimento_exames ae WHERE ae.id = l.atendimento_exame_id;
ALTER TABLE laudos ALTER COLUMN atendimento_id SET NOT NULL, ALTER COLUMN paciente_id SET NOT NULL;
ALTER TABLE laudos ADD CONSTRAINT fk_laudos_cadeia
    FOREIGN KEY (atendimento_exame_id, atendimento_id, paciente_id)
    REFERENCES atendimento_exames (id, atendimento_id, paciente_id) ON DELETE RESTRICT ON UPDATE CASCADE;
CREATE INDEX ix_laudos_paciente ON laudos (paciente_id) WHERE ativo;

-- Links e integrações usam este identificador, nunca o número sequencial
ALTER TABLE laudos ADD COLUMN id_publico uuid NOT NULL DEFAULT gen_random_uuid();
ALTER TABLE laudos ADD CONSTRAINT uq_laudos_id_publico UNIQUE (id_publico);

-- Quem grava só o exame (ou só o atendimento) não precisa repetir o resto da cadeia: o banco completa.
-- Se alguém mandar um paciente ou atendimento diferente, a chave composta recusa.
CREATE FUNCTION econ.tg_completar_cadeia_exame() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.paciente_id IS NULL THEN
        NEW.paciente_id := (SELECT paciente_id FROM atendimentos WHERE id = NEW.atendimento_id);
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER tg_05_cadeia BEFORE INSERT ON atendimento_exames
    FOR EACH ROW EXECUTE FUNCTION econ.tg_completar_cadeia_exame();

CREATE FUNCTION econ.tg_completar_cadeia_laudo() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.atendimento_id IS NULL OR NEW.paciente_id IS NULL THEN
        SELECT coalesce(NEW.atendimento_id, ae.atendimento_id), coalesce(NEW.paciente_id, ae.paciente_id)
          INTO NEW.atendimento_id, NEW.paciente_id
          FROM atendimento_exames ae WHERE ae.id = NEW.atendimento_exame_id;
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER tg_05_cadeia BEFORE INSERT ON laudos
    FOR EACH ROW EXECUTE FUNCTION econ.tg_completar_cadeia_laudo();

-- Depois que o laudo sai do rascunho, não se troca o paciente do atendimento nem o exame
CREATE FUNCTION econ.tg_cadeia_travada_atendimento() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.paciente_id IS DISTINCT FROM OLD.paciente_id
       AND EXISTS (SELECT 1 FROM laudos WHERE atendimento_id = OLD.id AND ativo AND status <> 'rascunho') THEN
        RAISE EXCEPTION 'Este atendimento já tem laudo pronto: não dá para trocar o paciente. Reabra o laudo antes.'
            USING ERRCODE = 'check_violation', HINT = 'ECON-LAU-03';
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER tg_06_cadeia_travada BEFORE UPDATE OF paciente_id ON atendimentos
    FOR EACH ROW EXECUTE FUNCTION econ.tg_cadeia_travada_atendimento();

CREATE FUNCTION econ.tg_cadeia_travada_exame() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF (NEW.atendimento_id, NEW.exame_id, NEW.exame_avulso_nome) IS DISTINCT FROM (OLD.atendimento_id, OLD.exame_id, OLD.exame_avulso_nome)
       AND EXISTS (SELECT 1 FROM laudos WHERE atendimento_exame_id = OLD.id AND ativo AND status <> 'rascunho') THEN
        RAISE EXCEPTION 'Este exame já tem laudo pronto: não dá para trocar o exame nem o atendimento. Reabra o laudo antes.'
            USING ERRCODE = 'check_violation', HINT = 'ECON-LAU-03';
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER tg_06_cadeia_travada BEFORE UPDATE OF atendimento_id, exame_id, exame_avulso_nome ON atendimento_exames
    FOR EACH ROW EXECUTE FUNCTION econ.tg_cadeia_travada_exame();

-- ---------------------------------------------------------------------
-- 2) Linhas, estruturas e sugestões da Marina sempre do mesmo laudo
--    (NOT VALID + validação: uma inconsistência antiga não impede a atualização, mas fica avisada)
-- ---------------------------------------------------------------------
ALTER TABLE laudo_estruturas ADD CONSTRAINT uq_laudo_estruturas_laudo UNIQUE (id, laudo_id);
ALTER TABLE laudo_linhas ADD CONSTRAINT uq_laudo_linhas_laudo UNIQUE (id, laudo_id);
ALTER TABLE laudo_linhas ADD CONSTRAINT fk_laudo_linhas_mesmo_laudo
    FOREIGN KEY (laudo_estrutura_id, laudo_id) REFERENCES laudo_estruturas (id, laudo_id) ON DELETE RESTRICT NOT VALID;
ALTER TABLE marina_propostas ADD CONSTRAINT fk_marina_estrutura_mesmo_laudo
    FOREIGN KEY (estrutura_id, laudo_id) REFERENCES laudo_estruturas (id, laudo_id) ON DELETE RESTRICT NOT VALID;
ALTER TABLE marina_propostas ADD CONSTRAINT fk_marina_ref_estrutura_mesmo_laudo
    FOREIGN KEY (ref_estrutura_id, laudo_id) REFERENCES laudo_estruturas (id, laudo_id) ON DELETE RESTRICT NOT VALID;
ALTER TABLE marina_propostas ADD CONSTRAINT fk_marina_linha_mesmo_laudo
    FOREIGN KEY (linha_id, laudo_id) REFERENCES laudo_linhas (id, laudo_id) ON DELETE RESTRICT NOT VALID;
ALTER TABLE marina_propostas ADD CONSTRAINT fk_marina_ref_linha_mesmo_laudo
    FOREIGN KEY (ref_linha_id, laudo_id) REFERENCES laudo_linhas (id, laudo_id) ON DELETE RESTRICT NOT VALID;

DO $$
DECLARE r record;
BEGIN
    FOR r IN SELECT * FROM (VALUES ('laudo_linhas', 'fk_laudo_linhas_mesmo_laudo'),
                                   ('marina_propostas', 'fk_marina_estrutura_mesmo_laudo'),
                                   ('marina_propostas', 'fk_marina_ref_estrutura_mesmo_laudo'),
                                   ('marina_propostas', 'fk_marina_linha_mesmo_laudo'),
                                   ('marina_propostas', 'fk_marina_ref_linha_mesmo_laudo')) v(tabela, restricao)
    LOOP
        BEGIN
            EXECUTE format('ALTER TABLE econ.%I VALIDATE CONSTRAINT %I', r.tabela, r.restricao);
        EXCEPTION WHEN foreign_key_violation THEN
            RAISE WARNING 'Dados antigos de % ligados a outro laudo (%): a regra vale para tudo o que for gravado daqui para a frente.',
                r.tabela, r.restricao;
        END;
    END LOOP;
END $$;

-- ---------------------------------------------------------------------
-- 3) Ciclo do laudo: só as mudanças previstas (as mesmas de Core/Laudo/CicloLaudo.cs)
--    rascunho → pronto → com_medica → assinado → entregue;  pronto/com_medica → assinado;
--    pronto/com_medica → rascunho (devolver);  assinado/entregue → rascunho (retificar, conferido no app).
-- ---------------------------------------------------------------------
CREATE FUNCTION econ.laudo_transicao_valida(de text, para text) RETURNS boolean LANGUAGE sql IMMUTABLE AS $$
    SELECT (de, para) IN (('rascunho', 'pronto'), ('pronto', 'com_medica'), ('pronto', 'assinado'), ('com_medica', 'assinado'),
                          ('assinado', 'entregue'), ('pronto', 'rascunho'), ('com_medica', 'rascunho'),
                          ('assinado', 'rascunho'), ('entregue', 'rascunho'))
$$;

CREATE FUNCTION econ.tg_laudo_ciclo() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'INSERT' THEN
        IF NEW.status <> 'rascunho' THEN
            RAISE EXCEPTION 'Laudo novo começa em elaboração (rascunho), não em "%".', NEW.status
                USING ERRCODE = 'check_violation', HINT = 'ECON-LAU-02';
        END IF;
    ELSIF NEW.status IS DISTINCT FROM OLD.status AND NOT econ.laudo_transicao_valida(OLD.status, NEW.status) THEN
        RAISE EXCEPTION 'Mudança de situação do laudo não permitida: % → %.', OLD.status, NEW.status
            USING ERRCODE = 'check_violation', HINT = 'ECON-LAU-02';
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER tg_07_ciclo BEFORE INSERT OR UPDATE OF status ON laudos
    FOR EACH ROW EXECUTE FUNCTION econ.tg_laudo_ciclo();

-- ---------------------------------------------------------------------
-- 4) Fora do rascunho, o conteúdo não muda (nem pelo app, nem pela Marina, nem direto no banco)
-- ---------------------------------------------------------------------
CREATE FUNCTION econ.tg_laudo_conteudo_travado() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF OLD.status <> 'rascunho'
       AND (NEW.usa_estrutura, NEW.titulo, NEW.linha_tecnica, NEW.rodape, NEW.impressao_diagnostica, NEW.observacoes, NEW.modelo_id,
            NEW.texto_final, NEW.atendimento_exame_id)
           IS DISTINCT FROM
           (OLD.usa_estrutura, OLD.titulo, OLD.linha_tecnica, OLD.rodape, OLD.impressao_diagnostica, OLD.observacoes, OLD.modelo_id,
            OLD.texto_final, OLD.atendimento_exame_id) THEN
        RAISE EXCEPTION 'Este laudo não está em elaboração: o conteúdo só muda depois de reabrir.'
            USING ERRCODE = 'check_violation', HINT = 'ECON-LAU-04';
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER tg_08_conteudo_travado BEFORE UPDATE ON laudos
    FOR EACH ROW EXECUTE FUNCTION econ.tg_laudo_conteudo_travado();

CREATE FUNCTION econ.tg_laudo_partes_travadas() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE v_status text;
BEGIN
    SELECT status INTO v_status FROM laudos WHERE id = NEW.laudo_id;
    IF v_status IS DISTINCT FROM 'rascunho' THEN
        RAISE EXCEPTION 'Este laudo não está em elaboração: o conteúdo só muda depois de reabrir.'
            USING ERRCODE = 'check_violation', HINT = 'ECON-LAU-04';
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER tg_08_conteudo_travado BEFORE INSERT OR UPDATE ON laudo_linhas
    FOR EACH ROW EXECUTE FUNCTION econ.tg_laudo_partes_travadas();
CREATE TRIGGER tg_08_conteudo_travado BEFORE INSERT OR UPDATE ON laudo_estruturas
    FOR EACH ROW EXECUTE FUNCTION econ.tg_laudo_partes_travadas();

-- A Marina só sugere em laudo em elaboração (antes: só bloqueava assinado/entregue)
CREATE OR REPLACE FUNCTION econ.tg_marina_proposta_laudo_aberto() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF EXISTS (SELECT 1 FROM laudos WHERE id = NEW.laudo_id AND status <> 'rascunho') THEN
        RAISE EXCEPTION 'O laudo não está em elaboração. Para mudar, reabra o laudo.' USING ERRCODE = 'check_violation';
    END IF;
    RETURN NEW;
END $$;

INSERT INTO versao_banco (versao, descricao) VALUES (14, 'Segurança do laudo: cadeia paciente→atendimento→exame→laudo no banco, id público, ciclo com mudanças permitidas e conteúdo travado fora do rascunho.');
