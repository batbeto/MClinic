-- =====================================================================
-- Econcenter — V007 — Status do atendimento, formas de pagamento e recebimentos
-- Pedido da cliente, 27/11/2026.
--
-- 1) Status
--    Confirmação: agendado, confirmado, sem_resposta, cancelado
--    Atendimento: aguardando, atendendo, laudo, finalizado
--    Nomes antigos convertidos: presente → aguardando, em_exame → atendendo,
--    aguardando_laudo → laudo, concluido → finalizado. "faltou" continua aceito.
-- 2) O status anda sozinho conforme o trabalho nos laudos (só para a frente):
--    médica clica "Começar atendimento" → atendendo (o programa chama econ.atendimento_avancar;
--    só olhar a fila NÃO muda nada) · laudo pronto/com a médica → laudo ·
--    todos os exames do atendimento assinados → finalizado (sai da fila de Laudos, fica na Agenda).
--    A recepção continua podendo mudar à mão para qualquer status.
-- 3) Formas de pagamento cadastráveis (Configurações) e pagamentos do atendimento.
--    "Recebido" = pagamentos de atendimentos FINALIZADOS.
--    A receita do Financeiro também passa a contar só atendimentos finalizados.
-- Só acrescenta/converte: nada é apagado.
-- =====================================================================
SET search_path = econ, public;

-- ---------------------------------------------------------------------
-- 1) Status
-- ---------------------------------------------------------------------
ALTER TABLE atendimentos DROP CONSTRAINT atendimentos_status_check;

UPDATE atendimentos
   SET status = CASE status
                    WHEN 'presente'         THEN 'aguardando'
                    WHEN 'em_exame'         THEN 'atendendo'
                    WHEN 'aguardando_laudo' THEN 'laudo'
                    WHEN 'concluido'        THEN 'finalizado'
                END
 WHERE status IN ('presente', 'em_exame', 'aguardando_laudo', 'concluido');

ALTER TABLE atendimentos ADD CONSTRAINT atendimentos_status_check
    CHECK (status IN ('agendado', 'confirmado', 'sem_resposta', 'cancelado', 'faltou',
                      'aguardando', 'atendendo', 'laudo', 'finalizado'));

-- Quando e quem mudou o status por último (o histórico completo fica em econ.auditoria)
ALTER TABLE atendimentos
    ADD COLUMN status_em         timestamptz NOT NULL DEFAULT now(),
    ADD COLUMN status_por        bigint REFERENCES usuarios (id) ON DELETE RESTRICT,
    ADD COLUMN status_automatico boolean NOT NULL DEFAULT false;  -- true quando foi o sistema que mudou

CREATE FUNCTION econ.tg_atendimento_status() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'INSERT' OR NEW.status IS DISTINCT FROM OLD.status THEN
        NEW.status_em  := now();
        NEW.status_por := econ.usuario_atual();
        NEW.status_automatico := coalesce(current_setting('econ.status_automatico', true), '') = 'sim';
        IF NEW.status = 'cancelado' AND NEW.cancelado_em IS NULL THEN
            NEW.cancelado_em  := now();
            NEW.cancelado_por := econ.usuario_atual();
        ELSIF TG_OP = 'UPDATE' AND OLD.status = 'cancelado' AND NEW.status <> 'cancelado' THEN
            NEW.cancelado_em  := NULL;   -- desfez o cancelamento
            NEW.cancelado_por := NULL;
        END IF;
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER tg_20_status BEFORE INSERT OR UPDATE ON atendimentos
    FOR EACH ROW EXECUTE FUNCTION econ.tg_atendimento_status();

-- Posição de cada status no fluxo do dia (para o avanço automático nunca voltar)
CREATE FUNCTION econ.ordem_status(p_status text) RETURNS int LANGUAGE sql IMMUTABLE AS $$
    SELECT CASE p_status
               WHEN 'aguardando' THEN 1 WHEN 'atendendo'  THEN 2
               WHEN 'laudo'      THEN 3 WHEN 'finalizado' THEN 4
               ELSE 0 END
$$;

-- Avança o status (nunca volta). Usada pelos gatilhos dos laudos e pelo programa.
-- Não mexe em atendimento cancelado ou que faltou.
CREATE FUNCTION econ.atendimento_avancar(p_atendimento_id bigint, p_novo text) RETURNS boolean
LANGUAGE plpgsql AS $$
DECLARE v_atual text;
BEGIN
    SELECT status INTO v_atual FROM atendimentos WHERE id = p_atendimento_id AND ativo;
    IF v_atual IS NULL OR v_atual IN ('cancelado', 'faltou')
       OR econ.ordem_status(p_novo) <= econ.ordem_status(v_atual) THEN
        RETURN false;
    END IF;
    PERFORM set_config('econ.status_automatico', 'sim', true);
    UPDATE atendimentos SET status = p_novo WHERE id = p_atendimento_id;
    PERFORM set_config('econ.status_automatico', '', true);
    RETURN true;
END $$;

-- Trabalho no laudo move o atendimento sozinho
CREATE FUNCTION econ.tg_laudo_move_atendimento() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE v_at bigint; v_faltam int;
BEGIN
    SELECT atendimento_id INTO v_at FROM atendimento_exames WHERE id = NEW.atendimento_exame_id;
    IF v_at IS NULL OR NOT NEW.ativo THEN RETURN NEW; END IF;

    IF NEW.status IN ('assinado', 'entregue') THEN
        SELECT count(*) INTO v_faltam
          FROM atendimento_exames ae
         WHERE ae.atendimento_id = v_at AND ae.ativo
           AND NOT EXISTS (SELECT 1 FROM laudos l
                            WHERE l.atendimento_exame_id = ae.id AND l.ativo
                              AND l.status IN ('assinado', 'entregue'));
        PERFORM econ.atendimento_avancar(v_at, CASE WHEN v_faltam = 0 THEN 'finalizado' ELSE 'laudo' END);
    ELSIF NEW.status IN ('pronto', 'com_medica') THEN
        PERFORM econ.atendimento_avancar(v_at, 'laudo');
    END IF;
    -- Rascunho/abrir para edição não muda o status: Atendendo só pelo botão "Começar atendimento".
    RETURN NEW;
END $$;
CREATE TRIGGER tg_50_move_atendimento AFTER INSERT OR UPDATE OF status, ativo ON laudos
    FOR EACH ROW EXECUTE FUNCTION econ.tg_laudo_move_atendimento();

-- Fila da tela de Laudos: atendimentos do dia que ainda não finalizaram (Finalizou só aparece na Agenda)
CREATE VIEW vw_fila_laudos AS
SELECT a.id AS atendimento_id, a.codigo AS atendimento_codigo, a.data_hora, a.urgencia, a.status,
       a.ordem_fila_laudo, p.id AS paciente_id, p.codigo AS paciente_codigo, p.nome AS paciente_nome,
       CASE WHEN a.status = 'aguardando' THEN a.status_em END AS chegou_em,
       (SELECT count(*) FROM atendimento_exames ae WHERE ae.atendimento_id = a.id AND ae.ativo) AS exames
  FROM atendimentos a
  JOIN pacientes p ON p.id = a.paciente_id
 WHERE a.ativo
   AND (a.data_hora AT TIME ZONE 'America/Fortaleza')::date = (now() AT TIME ZONE 'America/Fortaleza')::date
   AND a.status NOT IN ('finalizado', 'cancelado', 'faltou')
 ORDER BY a.ordem_fila_laudo NULLS LAST, a.data_hora;

CREATE INDEX ix_atendimentos_status_dia ON atendimentos (status, data_hora) WHERE ativo;

-- ---------------------------------------------------------------------
-- 2) Formas de pagamento (Configurações › Formas de pagamento)
--    disponivel = aparece na Agenda (Ativar/Desativar); ativo = não removida.
-- ---------------------------------------------------------------------
CREATE SEQUENCE seq_formas_pagamento START WITH 0 MINVALUE 0;
CREATE TABLE formas_pagamento (
    id              bigint PRIMARY KEY DEFAULT nextval('seq_formas_pagamento'),
    codigo          text GENERATED ALWAYS AS ('FP-' || lpad(id::text, 6, '0')) STORED UNIQUE,
    nome            text NOT NULL CHECK (length(btrim(nome)) BETWEEN 1 AND 40),
    ordem           integer NOT NULL DEFAULT 0,
    disponivel      boolean NOT NULL DEFAULT true,
    ativo           boolean NOT NULL DEFAULT true,
    criado_em       timestamptz NOT NULL DEFAULT now(),
    criado_por      bigint REFERENCES usuarios (id) ON DELETE RESTRICT,
    atualizado_em   timestamptz NOT NULL DEFAULT now(),
    atualizado_por  bigint REFERENCES usuarios (id) ON DELETE RESTRICT,
    desativado_em   timestamptz,
    desativado_por  bigint REFERENCES usuarios (id) ON DELETE RESTRICT,
    versao_linha    integer NOT NULL DEFAULT 1
);
CREATE UNIQUE INDEX ux_formas_pagamento_nome ON formas_pagamento (lower(btrim(nome))) WHERE ativo;

INSERT INTO formas_pagamento (nome, ordem) VALUES
    ('Pix', 1), ('Dinheiro', 2), ('Cartão de débito', 3), ('Cartão de crédito', 4);

-- ---------------------------------------------------------------------
-- 3) Pagamentos do atendimento (a recepção registra na Agenda)
--    "Desfazer pagamento" = ativo false (fica no histórico).
-- ---------------------------------------------------------------------
CREATE SEQUENCE seq_atendimento_pagamentos START WITH 0 MINVALUE 0;
CREATE TABLE atendimento_pagamentos (
    id                  bigint PRIMARY KEY DEFAULT nextval('seq_atendimento_pagamentos'),
    codigo              text GENERATED ALWAYS AS ('PG-' || lpad(id::text, 6, '0')) STORED UNIQUE,
    atendimento_id      bigint NOT NULL REFERENCES atendimentos (id) ON DELETE RESTRICT,
    forma_pagamento_id  bigint NOT NULL REFERENCES formas_pagamento (id) ON DELETE RESTRICT,
    valor               numeric(10,2) NOT NULL CHECK (valor > 0),
    pago_em             timestamptz NOT NULL DEFAULT now(),
    observacao          text,
    ativo               boolean NOT NULL DEFAULT true,
    criado_em           timestamptz NOT NULL DEFAULT now(),
    criado_por          bigint REFERENCES usuarios (id) ON DELETE RESTRICT,
    atualizado_em       timestamptz NOT NULL DEFAULT now(),
    atualizado_por      bigint REFERENCES usuarios (id) ON DELETE RESTRICT,
    desativado_em       timestamptz,
    desativado_por      bigint REFERENCES usuarios (id) ON DELETE RESTRICT,
    versao_linha        integer NOT NULL DEFAULT 1
);
CREATE INDEX ix_atendimento_pagamentos_at ON atendimento_pagamentos (atendimento_id) WHERE ativo;

-- Só aceita forma de pagamento disponível no momento do registro
CREATE FUNCTION econ.tg_pagamento_forma_valida() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF (TG_OP = 'INSERT' OR NEW.forma_pagamento_id IS DISTINCT FROM OLD.forma_pagamento_id)
       AND NOT EXISTS (SELECT 1 FROM formas_pagamento f
                        WHERE f.id = NEW.forma_pagamento_id AND f.ativo AND f.disponivel) THEN
        RAISE EXCEPTION 'Forma de pagamento indisponível. Veja Configurações › Formas de pagamento.'
              USING ERRCODE = 'check_violation';
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER tg_20_forma_valida BEFORE INSERT OR UPDATE ON atendimento_pagamentos
    FOR EACH ROW EXECUTE FUNCTION econ.tg_pagamento_forma_valida();

-- Triggers padrão: nunca apagar, quem fez, versão da linha, auditoria, aviso aos outros computadores
DO $$
DECLARE t text;
BEGIN
    FOREACH t IN ARRAY ARRAY['formas_pagamento', 'atendimento_pagamentos']
    LOOP
        EXECUTE format('CREATE TRIGGER tg_00_bloquear_delete BEFORE DELETE ON econ.%I
                        FOR EACH ROW EXECUTE FUNCTION econ.tg_bloquear_delete()', t);
        EXECUTE format('CREATE TRIGGER tg_00_bloquear_truncate BEFORE TRUNCATE ON econ.%I
                        FOR EACH STATEMENT EXECUTE FUNCTION econ.tg_bloquear_truncate()', t);
        EXECUTE format('CREATE TRIGGER tg_10_controle_linha BEFORE INSERT OR UPDATE ON econ.%I
                        FOR EACH ROW EXECUTE FUNCTION econ.tg_controle_linha()', t);
        EXECUTE format('CREATE TRIGGER tg_90_auditoria AFTER INSERT OR UPDATE ON econ.%I
                        FOR EACH ROW EXECUTE FUNCTION econ.tg_auditoria()', t);
        EXECUTE format('CREATE TRIGGER tg_95_notificar AFTER INSERT OR UPDATE ON econ.%I
                        FOR EACH ROW EXECUTE FUNCTION econ.tg_notificar()', t);
    END LOOP;
END $$;

-- ---------------------------------------------------------------------
-- 4) Receita e recebido
-- ---------------------------------------------------------------------
-- Receita do Financeiro: exames de atendimentos finalizados (particular e convênio)
CREATE OR REPLACE VIEW vw_receita_itens AS
SELECT (a.data_hora AT TIME ZONE 'America/Fortaleza')::date AS dia,
       a.data_hora,
       a.id   AS atendimento_id, a.codigo AS atendimento_codigo,
       p.id   AS paciente_id,    p.codigo AS paciente_codigo, p.nome AS paciente_nome,
       ae.id  AS atendimento_exame_id, ae.codigo AS exame_atendimento_codigo,
       coalesce(e.nome, ae.exame_avulso_nome) AS exame,
       a.forma_pagamento,
       c.nome AS convenio,
       ae.valor
  FROM atendimento_exames ae
  JOIN atendimentos a ON a.id = ae.atendimento_id
  JOIN pacientes p    ON p.id = a.paciente_id
  LEFT JOIN exames e    ON e.id = ae.exame_id
  LEFT JOIN convenios c ON c.id = a.convenio_id
 WHERE ae.ativo AND a.ativo
   AND a.status = 'finalizado';

-- Recebido: dinheiro que entrou de atendimentos finalizados. O dia é o do atendimento.
CREATE VIEW vw_recebido_itens AS
SELECT (a.data_hora AT TIME ZONE 'America/Fortaleza')::date AS dia,
       pg.id AS pagamento_id, pg.codigo AS pagamento_codigo, pg.pago_em,
       a.id  AS atendimento_id, a.codigo AS atendimento_codigo,
       p.nome AS paciente_nome,
       f.id  AS forma_pagamento_id, f.nome AS forma_pagamento,
       pg.valor
  FROM atendimento_pagamentos pg
  JOIN atendimentos a     ON a.id = pg.atendimento_id
  JOIN pacientes p        ON p.id = a.paciente_id
  JOIN formas_pagamento f ON f.id = pg.forma_pagamento_id
 WHERE pg.ativo AND a.ativo AND a.status = 'finalizado';

-- Pago e ainda não finalizado (aviso no cartão do Início)
CREATE VIEW vw_pago_nao_finalizado AS
SELECT (a.data_hora AT TIME ZONE 'America/Fortaleza')::date AS dia,
       a.id AS atendimento_id, a.codigo AS atendimento_codigo, a.status,
       p.nome AS paciente_nome, sum(pg.valor) AS valor
  FROM atendimento_pagamentos pg
  JOIN atendimentos a ON a.id = pg.atendimento_id
  JOIN pacientes p    ON p.id = a.paciente_id
 WHERE pg.ativo AND a.ativo AND a.status NOT IN ('finalizado', 'cancelado', 'faltou')
 GROUP BY 1, 2, 3, 4, 5;

-- Recebido por forma de pagamento no período (Início: de = até = hoje)
CREATE FUNCTION econ.recebido_por_forma(p_de date, p_ate date)
RETURNS TABLE (forma_pagamento text, atendimentos bigint, total numeric)
LANGUAGE sql STABLE AS $$
    SELECT forma_pagamento, count(DISTINCT atendimento_id), sum(valor)
      FROM econ.vw_recebido_itens
     WHERE dia BETWEEN p_de AND p_ate
     GROUP BY forma_pagamento
     ORDER BY sum(valor) DESC
$$;

-- ---------------------------------------------------------------------
-- 5) Permissão e acesso do usuário do programa
-- ---------------------------------------------------------------------
INSERT INTO permissoes (chave, grupo, descricao, ordem)
VALUES ('cfg_pagto', 'Configurações', 'Formas de pagamento', 26);
INSERT INTO perfil_permissoes (perfil_id, permissao_chave, permitido)
SELECT id, 'cfg_pagto', true FROM perfis WHERE nome = 'Administrador';

DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'econcenter_app') THEN
        GRANT SELECT, INSERT, UPDATE ON econ.formas_pagamento, econ.atendimento_pagamentos TO econcenter_app;
        GRANT SELECT ON econ.vw_recebido_itens, econ.vw_pago_nao_finalizado, econ.vw_fila_laudos TO econcenter_app;
        GRANT USAGE, SELECT ON SEQUENCE econ.seq_formas_pagamento, econ.seq_atendimento_pagamentos TO econcenter_app;
        GRANT EXECUTE ON FUNCTION econ.recebido_por_forma(date, date), econ.atendimento_avancar(bigint, text),
                                  econ.ordem_status(text) TO econcenter_app;
    END IF;
END $$;

INSERT INTO versao_banco (versao, descricao)
VALUES (7, 'Status do atendimento automático, formas de pagamento e recebido (só finalizados)');
