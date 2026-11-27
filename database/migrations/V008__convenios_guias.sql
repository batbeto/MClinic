-- =====================================================================
-- V008 — Fase 5: Convênios, guias SP/SADT, lotes e glosas
--   * Convênio: como enviar as guias (XML no portal, webservice ou digitação).
--   * Guia: uma por exame do atendimento (o código TUSS e o valor são do exame),
--     com validade da carteirinha, situação "realizada", pagamento e recurso de glosa.
--   * As guias nascem sozinhas: quando a recepção marca um exame por convênio na Agenda,
--     econ.guias_sincronizar(atendimento) cria/atualiza as guias. Cancelou/faltou → a guia sai
--     (ativo = false, nada se apaga); Finalizou → a guia autorizada vira "realizada".
--   * Guia que já entrou em lote não é mais mexida pela Agenda.
-- =====================================================================
SET search_path = econ, public;

-- ---------------------------------------------------------------------
-- 1) Convênio
-- ---------------------------------------------------------------------
ALTER TABLE convenios
    ADD COLUMN forma_envio text NOT NULL DEFAULT 'xml_portal'
        CHECK (forma_envio IN ('xml_portal', 'webservice', 'digitacao'));

-- Médico solicitante: CRM e UF vão na guia SP/SADT (TISS)
ALTER TABLE medicos
    ADD COLUMN crm    text,
    ADD COLUMN crm_uf text CHECK (crm_uf IS NULL OR crm_uf ~ '^[A-Z]{2}$');

-- ---------------------------------------------------------------------
-- 2) Guia por exame
-- ---------------------------------------------------------------------
ALTER TABLE guias
    ADD COLUMN atendimento_exame_id bigint REFERENCES atendimento_exames (id) ON DELETE RESTRICT,
    ADD COLUMN codigo_tuss          text,
    ADD COLUMN validade_carteirinha date,
    ADD COLUMN valor_pago           numeric(12,2) NOT NULL DEFAULT 0,
    ADD COLUMN pago_em              date,
    ADD COLUMN recurso_texto        text,
    ADD COLUMN recurso_em           timestamptz;

ALTER TABLE guias DROP CONSTRAINT guias_status_check;
ALTER TABLE guias ADD CONSTRAINT guias_status_check
    CHECK (status IN ('pendente', 'autorizada', 'realizada', 'em_lote', 'enviada',
                      'paga', 'glosada', 'glosa_parcial', 'recurso'));

CREATE UNIQUE INDEX ux_guias_exame ON guias (atendimento_exame_id) WHERE ativo;
CREATE INDEX ix_guias_lote ON guias (lote_id) WHERE ativo;
CREATE INDEX ix_lotes_convenio ON lotes (convenio_id, competencia) WHERE ativo;

-- Cria/atualiza as guias de um atendimento a partir da Agenda. Idempotente.
CREATE FUNCTION econ.guias_sincronizar(p_atendimento_id bigint) RETURNS void
LANGUAGE plpgsql AS $$
DECLARE
    a  record;
    e  record;
    g  record;
    v_quer       boolean;
    v_tem        boolean;
    v_exige      boolean;
    v_tuss       text;
    v_status     text;
BEGIN
    SELECT * INTO a FROM atendimentos WHERE id = p_atendimento_id;
    IF NOT FOUND THEN RETURN; END IF;
    SELECT coalesce(exige_senha, false) INTO v_exige FROM convenios WHERE id = a.convenio_id;

    FOR e IN SELECT ae.*, ex.codigo_tuss AS tuss_exame
               FROM atendimento_exames ae LEFT JOIN exames ex ON ex.id = ae.exame_id
              WHERE ae.atendimento_id = p_atendimento_id
    LOOP
        v_quer := a.ativo AND e.ativo AND a.forma_pagamento = 'convenio' AND a.convenio_id IS NOT NULL
                  AND a.status NOT IN ('cancelado', 'faltou');

        -- a guia mais recente deste exame (ativa ou não)
        SELECT * INTO g FROM guias WHERE atendimento_exame_id = e.id ORDER BY ativo DESC, id DESC LIMIT 1;
        v_tem := FOUND;

        IF NOT v_quer THEN
            -- sai só a guia que ainda não foi para lote
            IF v_tem AND g.ativo AND g.status IN ('pendente', 'autorizada', 'realizada') THEN
                UPDATE guias SET ativo = false WHERE id = g.id;
            END IF;
            CONTINUE;
        END IF;

        SELECT coalesce(cp.codigo_tuss, e.tuss_exame) INTO v_tuss
          FROM (SELECT 1) x
          LEFT JOIN convenio_precos cp ON cp.ativo AND cp.convenio_id = a.convenio_id AND cp.exame_id = e.exame_id;

        IF NOT v_tem THEN
            v_status := CASE WHEN a.status = 'finalizado' THEN 'realizada'
                             WHEN v_exige AND a.senha_autorizacao IS NULL THEN 'pendente'
                             ELSE 'autorizada' END;
            INSERT INTO guias (atendimento_id, atendimento_exame_id, convenio_id, carteirinha, senha, codigo_tuss, valor, status)
            VALUES (a.id, e.id, a.convenio_id, a.carteirinha, a.senha_autorizacao, v_tuss, e.valor, v_status);
        ELSIF g.status IN ('pendente', 'autorizada', 'realizada') THEN
            v_status := g.status;
            IF v_status = 'pendente' AND (NOT v_exige OR coalesce(a.senha_autorizacao, g.senha) IS NOT NULL) THEN
                v_status := 'autorizada';
            END IF;
            IF v_status = 'autorizada' AND a.status = 'finalizado' THEN v_status := 'realizada'; END IF;
            UPDATE guias
               SET ativo = true, convenio_id = a.convenio_id,
                   carteirinha = coalesce(a.carteirinha, g.carteirinha),
                   senha = coalesce(a.senha_autorizacao, g.senha),
                   codigo_tuss = coalesce(g.codigo_tuss, v_tuss),
                   valor = e.valor, status = v_status
             WHERE id = g.id
               AND (NOT g.ativo OR g.convenio_id IS DISTINCT FROM a.convenio_id
                    OR g.carteirinha IS DISTINCT FROM coalesce(a.carteirinha, g.carteirinha)
                    OR g.senha IS DISTINCT FROM coalesce(a.senha_autorizacao, g.senha)
                    OR g.codigo_tuss IS DISTINCT FROM coalesce(g.codigo_tuss, v_tuss)
                    OR g.valor IS DISTINCT FROM e.valor OR g.status IS DISTINCT FROM v_status);
        END IF;
        -- guia em lote/enviada/paga/glosada: a Agenda não mexe mais
    END LOOP;
END $$;

CREATE FUNCTION econ.tg_guias_do_atendimento() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    PERFORM econ.guias_sincronizar(CASE WHEN TG_TABLE_NAME = 'atendimentos' THEN NEW.id ELSE NEW.atendimento_id END);
    RETURN NEW;
END $$;

CREATE TRIGGER tg_60_guias AFTER INSERT OR UPDATE OF status, ativo, forma_pagamento, convenio_id, carteirinha, senha_autorizacao
    ON atendimentos FOR EACH ROW EXECUTE FUNCTION econ.tg_guias_do_atendimento();
CREATE TRIGGER tg_60_guias AFTER INSERT OR UPDATE OF ativo, valor, exame_id
    ON atendimento_exames FOR EACH ROW EXECUTE FUNCTION econ.tg_guias_do_atendimento();

-- Tempo real nas telas de Convênios
CREATE TRIGGER tg_95_notificar AFTER INSERT OR UPDATE ON guias FOR EACH ROW EXECUTE FUNCTION econ.tg_notificar();
CREATE TRIGGER tg_95_notificar AFTER INSERT OR UPDATE ON lotes FOR EACH ROW EXECUTE FUNCTION econ.tg_notificar();

-- Guias dos atendimentos por convênio que já existem
DO $$
DECLARE r record;
BEGIN
    FOR r IN SELECT id FROM atendimentos WHERE forma_pagamento = 'convenio' LOOP
        PERFORM econ.guias_sincronizar(r.id);
    END LOOP;
END $$;

-- ---------------------------------------------------------------------
-- 3) Acesso do usuário do programa
-- ---------------------------------------------------------------------
DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'econcenter_app') THEN
        GRANT SELECT, INSERT, UPDATE ON econ.guias, econ.lotes, econ.convenios, econ.convenio_precos TO econcenter_app;
        GRANT EXECUTE ON FUNCTION econ.guias_sincronizar(bigint) TO econcenter_app;
    END IF;
END $$;

INSERT INTO versao_banco (versao, descricao)
VALUES (8, 'Convênios: guias SP/SADT por exame (nascem da Agenda), lotes e glosas');
