-- =====================================================================
-- V010 — Fase 6: WhatsApp (atendimento, mensagens padronizadas e envios automáticos)
--   * mensagens: vira o histórico das conversas (saída e entrada), com fila de envio
--     (pendente → enviando → enviada/entregue/lida; falhou) e respostas "1"/"2".
--   * modelos_mensagem: mensagens padronizadas com variáveis automáticas ({paciente}, {data}…)
--     e campos para preencher na hora ({c1}, {c2}…). As automáticas ligam um modelo a um evento.
--   * Permissão wa_atender (Administrador e Recepção).
-- =====================================================================
SET search_path = econ, public;

-- ---------------------------------------------------------------------
-- 1) Mensagens padronizadas
-- ---------------------------------------------------------------------
CREATE SEQUENCE seq_modelos_mensagem START WITH 0 MINVALUE 0;
CREATE TABLE modelos_mensagem (
    id              bigint PRIMARY KEY DEFAULT nextval('seq_modelos_mensagem'),
    codigo          text GENERATED ALWAYS AS ('MSG-' || lpad(id::text, 6, '0')) STORED UNIQUE,
    nome            text NOT NULL CHECK (length(btrim(nome)) BETWEEN 1 AND 60),
    texto           text NOT NULL CHECK (length(btrim(texto)) BETWEEN 1 AND 2000),
    -- evento que dispara sozinho (null = só manual)
    automatico      text CHECK (automatico IN ('confirmacao', 'lembrete', 'resultado', 'falta')),
    -- rótulos dos campos {c1}, {c2}… mostrados na hora de enviar: [{"chave":"c1","rotulo":"Valor"}]
    campos          jsonb NOT NULL DEFAULT '[]',
    -- nome do modelo aprovado na Meta (API oficial); as variáveis vão como parâmetros na ordem do texto
    modelo_meta     text,
    ordem           integer NOT NULL DEFAULT 0,
    ativo           boolean NOT NULL DEFAULT true,
    criado_em       timestamptz NOT NULL DEFAULT now(),
    criado_por      bigint,
    atualizado_em   timestamptz NOT NULL DEFAULT now(),
    atualizado_por  bigint,
    desativado_em   timestamptz,
    desativado_por  bigint,
    versao_linha    integer NOT NULL DEFAULT 1
);
CREATE UNIQUE INDEX ux_modelos_mensagem_nome ON modelos_mensagem (lower(nome)) WHERE ativo;
CREATE UNIQUE INDEX ux_modelos_mensagem_auto ON modelos_mensagem (automatico) WHERE ativo AND automatico IS NOT NULL;

-- ---------------------------------------------------------------------
-- 2) Mensagens = conversas
-- ---------------------------------------------------------------------
ALTER TABLE mensagens
    ADD COLUMN direcao        text NOT NULL DEFAULT 'saida' CHECK (direcao IN ('saida', 'entrada')),
    ADD COLUMN telefone       text,            -- só dígitos, com 55 (chave da conversa)
    ADD COLUMN modelo_id      bigint REFERENCES modelos_mensagem (id) ON DELETE RESTRICT,
    ADD COLUMN nome_contato   text,            -- nome que veio do WhatsApp (entrada)
    ADD COLUMN lida_em        timestamptz,     -- entrada lida no painel
    ADD COLUMN arquivo_nome   text,            -- documento enviado (ex.: laudo em PDF)
    ADD COLUMN tentativas     integer NOT NULL DEFAULT 0,
    ADD COLUMN agendada_para  timestamptz,
    ADD COLUMN recebida_em    timestamptz;

ALTER TABLE mensagens DROP CONSTRAINT mensagens_tipo_check;
ALTER TABLE mensagens ADD CONSTRAINT mensagens_tipo_check
    CHECK (tipo IN ('confirmacao', 'preparo', 'lembrete', 'resultado', 'falta', 'manual', 'laudo', 'recebida', 'teste', 'outro'));
ALTER TABLE mensagens DROP CONSTRAINT mensagens_status_check;
ALTER TABLE mensagens ADD CONSTRAINT mensagens_status_check
    CHECK (status IN ('pendente', 'enviando', 'enviada', 'entregue', 'lida', 'respondida', 'falhou', 'recebida'));

UPDATE mensagens SET telefone = econ.so_digitos(destino) WHERE telefone IS NULL;

CREATE INDEX ix_mensagens_conversa ON mensagens (telefone, criado_em DESC);
CREATE INDEX ix_mensagens_fila ON mensagens (id) WHERE status = 'pendente' AND direcao = 'saida';
CREATE INDEX ix_mensagens_nao_lidas ON mensagens (telefone) WHERE direcao = 'entrada' AND lida_em IS NULL;
-- uma automática de cada tipo por atendimento (vários computadores geram ao mesmo tempo sem duplicar)
CREATE UNIQUE INDEX ux_mensagens_automatica ON mensagens (atendimento_id, tipo)
    WHERE direcao = 'saida' AND tipo IN ('confirmacao', 'lembrete', 'resultado', 'falta');
-- a mesma mensagem recebida não entra duas vezes
CREATE UNIQUE INDEX ux_mensagens_externa ON mensagens (id_externo) WHERE direcao = 'entrada' AND id_externo IS NOT NULL;
CREATE INDEX ix_mensagens_externo_saida ON mensagens (id_externo) WHERE direcao = 'saida' AND id_externo IS NOT NULL;

-- Conversas do painel: uma linha por telefone, com o paciente (se o número for de um cadastro)
CREATE VIEW vw_conversas AS
SELECT m.telefone,
       max(m.criado_em) AS ultima_em,
       (array_agg(m.conteudo ORDER BY m.criado_em DESC, m.id DESC))[1] AS ultima_texto,
       (array_agg(m.direcao  ORDER BY m.criado_em DESC, m.id DESC))[1] AS ultima_direcao,
       count(*) FILTER (WHERE m.direcao = 'entrada' AND m.lida_em IS NULL) AS nao_lidas,
       (array_agg(m.paciente_id ORDER BY m.criado_em DESC) FILTER (WHERE m.paciente_id IS NOT NULL))[1] AS paciente_id,
       (array_agg(m.nome_contato ORDER BY m.criado_em DESC) FILTER (WHERE m.nome_contato IS NOT NULL))[1] AS nome_contato,
       bool_or(m.direcao = 'entrada' AND m.resposta = '2' AND m.criado_em > now() - interval '7 days') AS pediu_remarcar,
       bool_or(m.status = 'falhou' AND m.criado_em > now() - interval '7 days') AS com_falha
  FROM mensagens m
 WHERE m.telefone IS NOT NULL AND m.telefone <> ''
 GROUP BY m.telefone;

-- Link do paciente: o endereço (com o token) vai cifrado pelo app, para a mensagem "Resultado pronto" poder usá-lo;
-- token_hash continua sendo o que a nuvem confere.
ALTER TABLE links_paciente
    ADD COLUMN url_cifrada bytea,
    ADD COLUMN titulo      text,
    ADD COLUMN arquivos    integer NOT NULL DEFAULT 0;
CREATE INDEX ix_links_paciente_atendimento ON links_paciente (atendimento_id) WHERE ativo;

-- ---------------------------------------------------------------------
-- 3) Mensagens padronizadas iniciais (a clínica edita na tela)
-- ---------------------------------------------------------------------
INSERT INTO modelos_mensagem (nome, texto, automatico, ordem) VALUES
('Confirmação ao marcar',
 E'Olá, {paciente}! Seu exame de {exames} está marcado para {dia_semana}, {data}, às {hora}, na {clinica}.\nEndereço: {endereco}\n\nPreparo: {preparo}\n\nResponda 1 para confirmar ou 2 para remarcar.',
 'confirmacao', 1),
('Lembrete na véspera',
 E'Olá, {paciente}! Lembrete: amanhã, {data}, às {hora}, você tem exame de {exames} na {clinica}.\n\nPreparo: {preparo}\n\nResponda 1 para confirmar ou 2 para remarcar.',
 'lembrete', 2),
('Resultado pronto',
 E'Olá, {paciente}! O resultado do seu exame de {exames} está pronto.\nVeja o laudo aqui: {link}\nCódigo de acesso: {codigo}\n(válido até {validade})',
 'resultado', 3),
('Paciente faltou',
 E'Olá, {paciente}! Sentimos sua falta hoje no exame de {exames}. Quer marcar um novo horário? É só responder esta mensagem.',
 'falta', 4);

INSERT INTO modelos_mensagem (nome, texto, campos, ordem) VALUES
('Valor do exame',
 E'Olá! O exame de {c1} custa R$ {c2} no particular. Quer marcar um horário?',
 '[{"chave":"c1","rotulo":"Exame"},{"chave":"c2","rotulo":"Valor"}]', 10),
('Horário de atendimento',
 E'Atendemos de {c1}, das {c2} às {c3}. Endereço: {endereco}.',
 '[{"chave":"c1","rotulo":"Dias"},{"chave":"c2","rotulo":"Abre às"},{"chave":"c3","rotulo":"Fecha às"}]', 11),
('Pedir documentos do convênio',
 E'Olá, {paciente}! Para o exame pelo {c1}, traga a carteirinha, um documento com foto e o pedido médico{c2}.',
 '[{"chave":"c1","rotulo":"Convênio"},{"chave":"c2","rotulo":"Observação (opcional)"}]', 12);

-- ---------------------------------------------------------------------
-- 4) Triggers da tabela nova e permissão
-- ---------------------------------------------------------------------
DO $$
DECLARE t text;
BEGIN
    FOREACH t IN ARRAY ARRAY['modelos_mensagem']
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
CREATE TRIGGER tg_95_notificar AFTER INSERT OR UPDATE ON integracoes FOR EACH ROW EXECUTE FUNCTION econ.tg_notificar();

INSERT INTO permissoes (chave, grupo, descricao, ordem)
VALUES ('wa_atender', 'WhatsApp', 'Atender pelo WhatsApp (conversas e mensagens padronizadas)', 27);
INSERT INTO perfil_permissoes (perfil_id, permissao_chave, permitido)
SELECT id, 'wa_atender', nome IN ('Administrador', 'Recepção') FROM perfis WHERE ativo;

DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'econcenter_app') THEN
        GRANT SELECT, INSERT, UPDATE ON econ.modelos_mensagem, econ.mensagens, econ.integracoes, econ.configuracoes, econ.links_paciente TO econcenter_app;
        GRANT SELECT ON econ.vw_conversas TO econcenter_app;
        GRANT USAGE, SELECT ON SEQUENCE econ.seq_modelos_mensagem, econ.seq_mensagens, econ.seq_integracoes, econ.seq_links_paciente TO econcenter_app;
    END IF;
END $$;

INSERT INTO versao_banco (versao, descricao)
VALUES (10, 'WhatsApp: conversas, mensagens padronizadas com {c1}…{cN} e envios automáticos');
