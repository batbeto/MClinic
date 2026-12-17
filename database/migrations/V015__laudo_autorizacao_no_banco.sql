-- =====================================================================
-- Econcenter — V015 — Correções da auditoria hostil da V014 (17/12/2026)
-- P0-1  Laudo que já saiu do rascunho nunca muda de paciente, atendimento ou exame, mesmo desativado
--       (a trava da V014 olhava só laudos ativos e a cascata podia trocar a identidade de um laudo assinado inativo).
--       Laudo assinado ou entregue não pode ser desativado.
-- P0-2  Mudar a situação do laudo só pela função econ.laudo_mudar_situacao (o app perde o UPDATE direto da coluna status,
--       em papeis_e_permissoes.sql). A função confere a permissão do usuário da sessão, exige motivo para reabrir
--       e registra cada mudança em laudo_transicoes (só inclusão).
-- P0-3  Concorrência: incluir/alterar linha ou estrutura trava o laudo (FOR SHARE) até o fim da transação;
--       mudar a situação trava a linha (FOR UPDATE). Uma das duas espera a outra e confere de novo.
-- P1    Dados antigos ligados ao laudo errado ficam listados em integridade_pendencias, para o administrador resolver.
-- Limite conhecido (escrito no plano): o banco identifica o usuário por econ.usuario_id, que o app define ao abrir a conexão.
-- Quem tiver a senha do econcenter_app consegue se passar por outro usuário; essa senha fica cifrada (DPAPI) e nunca aparece.
-- Testada sobre V001–V014 em PostgreSQL 16 (17/12/2026).
-- =====================================================================
SET search_path = econ, public;

-- ---------------------------------------------------------------------
-- P0-1  Identidade histórica
-- ---------------------------------------------------------------------
CREATE OR REPLACE FUNCTION econ.tg_cadeia_travada_atendimento() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.paciente_id IS DISTINCT FROM OLD.paciente_id
       AND EXISTS (SELECT 1 FROM laudos WHERE atendimento_id = OLD.id AND status <> 'rascunho') THEN   -- ativo ou não
        RAISE EXCEPTION 'Este atendimento já tem laudo pronto: não dá para trocar o paciente. Reabra o laudo antes.'
            USING ERRCODE = 'check_violation', HINT = 'ECON-LAU-03';
    END IF;
    RETURN NEW;
END $$;

CREATE OR REPLACE FUNCTION econ.tg_cadeia_travada_exame() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF (NEW.atendimento_id, NEW.paciente_id, NEW.exame_id, NEW.exame_avulso_nome)
       IS DISTINCT FROM (OLD.atendimento_id, OLD.paciente_id, OLD.exame_id, OLD.exame_avulso_nome)
       AND EXISTS (SELECT 1 FROM laudos WHERE atendimento_exame_id = OLD.id AND status <> 'rascunho') THEN   -- ativo ou não
        RAISE EXCEPTION 'Este exame já tem laudo pronto: não dá para trocar o exame nem o atendimento. Reabra o laudo antes.'
            USING ERRCODE = 'check_violation', HINT = 'ECON-LAU-03';
    END IF;
    RETURN NEW;
END $$;
DROP TRIGGER tg_06_cadeia_travada ON atendimento_exames;
CREATE TRIGGER tg_06_cadeia_travada BEFORE UPDATE OF atendimento_id, paciente_id, exame_id, exame_avulso_nome ON atendimento_exames
    FOR EACH ROW EXECUTE FUNCTION econ.tg_cadeia_travada_exame();

-- Segunda barreira no próprio laudo: fora do rascunho, nem conteúdo nem identidade mudam (nem por cascata);
-- assinado ou entregue não é desativado.
CREATE OR REPLACE FUNCTION econ.tg_laudo_conteudo_travado() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF OLD.status <> 'rascunho'
       AND (NEW.usa_estrutura, NEW.titulo, NEW.linha_tecnica, NEW.rodape, NEW.impressao_diagnostica, NEW.observacoes, NEW.modelo_id,
            NEW.texto_final, NEW.atendimento_exame_id, NEW.atendimento_id, NEW.paciente_id, NEW.id_publico)
           IS DISTINCT FROM
           (OLD.usa_estrutura, OLD.titulo, OLD.linha_tecnica, OLD.rodape, OLD.impressao_diagnostica, OLD.observacoes, OLD.modelo_id,
            OLD.texto_final, OLD.atendimento_exame_id, OLD.atendimento_id, OLD.paciente_id, OLD.id_publico) THEN
        RAISE EXCEPTION 'Este laudo não está em elaboração: o conteúdo e o paciente só mudam depois de reabrir.'
            USING ERRCODE = 'check_violation', HINT = 'ECON-LAU-04';
    END IF;
    IF NEW.ativo IS DISTINCT FROM OLD.ativo AND OLD.status IN ('assinado', 'entregue') THEN
        RAISE EXCEPTION 'Laudo assinado não é desativado. Para corrigir, retifique.'
            USING ERRCODE = 'check_violation', HINT = 'ECON-LAU-04';
    END IF;
    RETURN NEW;
END $$;

-- ---------------------------------------------------------------------
-- P0-3  Concorrência entre editar e mudar a situação
-- ---------------------------------------------------------------------
CREATE OR REPLACE FUNCTION econ.tg_laudo_partes_travadas() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE v_status text;
BEGIN
    -- FOR SHARE: quem muda a situação (FOR UPDATE / UPDATE) espera esta transação terminar, e vice-versa;
    -- quem esperou lê a situação já confirmada.
    SELECT status INTO v_status FROM laudos WHERE id = NEW.laudo_id FOR SHARE;
    IF v_status IS DISTINCT FROM 'rascunho' THEN
        RAISE EXCEPTION 'Este laudo não está em elaboração: o conteúdo só muda depois de reabrir.'
            USING ERRCODE = 'check_violation', HINT = 'ECON-LAU-04';
    END IF;
    RETURN NEW;
END $$;

-- ---------------------------------------------------------------------
-- P0-2  Mudança de situação só pela função, com permissão, motivo e registro
-- ---------------------------------------------------------------------
CREATE SEQUENCE seq_laudo_transicoes START WITH 0 MINVALUE 0;
CREATE TABLE laudo_transicoes (
    id          bigint PRIMARY KEY DEFAULT nextval('seq_laudo_transicoes'),
    laudo_id    bigint NOT NULL REFERENCES laudos (id) ON DELETE RESTRICT,
    de          text NOT NULL,
    para        text NOT NULL,
    motivo      text,
    usuario_id  bigint REFERENCES usuarios (id) ON DELETE RESTRICT,
    estacao     text,
    em          timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX ix_laudo_transicoes_laudo ON laudo_transicoes (laudo_id, em);
CREATE TRIGGER tg_00_bloquear_delete BEFORE DELETE ON laudo_transicoes FOR EACH ROW EXECUTE FUNCTION econ.tg_bloquear_delete();
CREATE TRIGGER tg_00_bloquear_truncate BEFORE TRUNCATE ON laudo_transicoes FOR EACH STATEMENT EXECUTE FUNCTION econ.tg_bloquear_truncate();
CREATE FUNCTION econ.tg_so_inclusao() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'Registro histórico: não pode ser alterado.' USING ERRCODE = 'insufficient_privilege';
END $$;
CREATE TRIGGER tg_01_so_inclusao BEFORE UPDATE ON laudo_transicoes FOR EACH ROW EXECUTE FUNCTION econ.tg_so_inclusao();

-- Permissão exigida para cada mudança (as mesmas chaves das telas)
CREATE FUNCTION econ.laudo_permissao_transicao(de text, para text) RETURNS text LANGUAGE sql IMMUTABLE AS $$
    SELECT CASE
        WHEN para = 'assinado' THEN 'ld_assinar'
        WHEN para = 'entregue' THEN 'ld_enviar'
        WHEN para = 'rascunho' AND de IN ('assinado', 'entregue') THEN 'ld_retificar'
        ELSE 'ld_preencher'                                  -- pronto, com_medica e devolver pronto/com_medica
    END
$$;

CREATE FUNCTION econ.usuario_pode(p_usuario bigint, p_chave text) RETURNS boolean LANGUAGE sql STABLE AS $$
    SELECT EXISTS (
        SELECT 1 FROM econ.usuarios u
         WHERE u.id = p_usuario AND u.ativo AND (u.bloqueado_ate IS NULL OR u.bloqueado_ate < now())
           AND (u.perfil_id = 0
                OR EXISTS (SELECT 1 FROM econ.perfil_permissoes pp
                            WHERE pp.perfil_id = u.perfil_id AND pp.permissao_chave = p_chave AND pp.permitido)))
$$;

-- Devolve a nova versao_linha; NULL quando p_versao não bate (o app avisa "alterado em outro computador").
CREATE FUNCTION econ.laudo_mudar_situacao(p_laudo bigint, p_para text, p_motivo text DEFAULT NULL, p_versao integer DEFAULT NULL)
RETURNS integer LANGUAGE plpgsql SECURITY DEFINER SET search_path = econ, pg_temp AS $$
DECLARE
    v_de      text;
    v_versao  integer;
    v_ativo   boolean;
    v_usuario bigint := econ.usuario_atual();
    v_chave   text;
    v_nova    integer;
BEGIN
    SELECT status, versao_linha, ativo INTO v_de, v_versao, v_ativo FROM econ.laudos WHERE id = p_laudo FOR UPDATE;
    IF NOT FOUND THEN
        RAISE EXCEPTION 'Laudo não encontrado.' USING ERRCODE = 'no_data_found', HINT = 'ECON-LAU-05';
    END IF;
    IF p_versao IS NOT NULL AND p_versao <> v_versao THEN
        RETURN NULL;
    END IF;
    IF NOT v_ativo THEN
        RAISE EXCEPTION 'Este laudo está desativado.' USING ERRCODE = 'check_violation', HINT = 'ECON-LAU-05';
    END IF;
    IF NOT econ.laudo_transicao_valida(v_de, p_para) THEN
        RAISE EXCEPTION 'Mudança de situação do laudo não permitida: % → %.', v_de, p_para
            USING ERRCODE = 'check_violation', HINT = 'ECON-LAU-02';
    END IF;
    v_chave := econ.laudo_permissao_transicao(v_de, p_para);
    IF NOT econ.usuario_pode(v_usuario, v_chave) THEN
        RAISE EXCEPTION 'Você não tem permissão para esta mudança (%).', v_chave
            USING ERRCODE = 'insufficient_privilege', HINT = 'ECON-LAU-06';
    END IF;
    IF p_para = 'rascunho' AND length(trim(coalesce(p_motivo, ''))) < 5 THEN
        RAISE EXCEPTION 'Para reabrir o laudo, escreva o motivo.' USING ERRCODE = 'check_violation', HINT = 'ECON-LAU-07';
    END IF;

    UPDATE econ.laudos SET
        status       = p_para,
        pronto_em    = CASE WHEN p_para = 'pronto' THEN now() WHEN p_para = 'rascunho' THEN NULL ELSE pronto_em END,
        pronto_por   = CASE WHEN p_para = 'pronto' THEN v_usuario WHEN p_para = 'rascunho' THEN NULL ELSE pronto_por END,
        assinado_em  = CASE WHEN p_para = 'assinado' THEN now() ELSE assinado_em END,
        assinado_por = CASE WHEN p_para = 'assinado' THEN v_usuario ELSE assinado_por END
     WHERE id = p_laudo
     RETURNING versao_linha INTO v_nova;

    INSERT INTO econ.laudo_transicoes (laudo_id, de, para, motivo, usuario_id, estacao)
    VALUES (p_laudo, v_de, p_para, nullif(trim(p_motivo), ''), v_usuario, econ.estacao_atual());
    RETURN v_nova;
END $$;

-- ---------------------------------------------------------------------
-- P1  Dados antigos ligados ao laudo errado: lista para o administrador
-- ---------------------------------------------------------------------
CREATE SEQUENCE seq_integridade_pendencias START WITH 0 MINVALUE 0;
CREATE TABLE integridade_pendencias (
    id            bigint PRIMARY KEY DEFAULT nextval('seq_integridade_pendencias'),
    tabela        text NOT NULL,
    registro_id   bigint NOT NULL,
    regra         text NOT NULL,
    detectado_em  timestamptz NOT NULL DEFAULT now(),
    resolvido_em  timestamptz,
    resolvido_por bigint REFERENCES usuarios (id) ON DELETE RESTRICT,
    UNIQUE (tabela, registro_id, regra)
);
CREATE TRIGGER tg_00_bloquear_delete BEFORE DELETE ON integridade_pendencias FOR EACH ROW EXECUTE FUNCTION econ.tg_bloquear_delete();
CREATE TRIGGER tg_00_bloquear_truncate BEFORE TRUNCATE ON integridade_pendencias FOR EACH STATEMENT EXECUTE FUNCTION econ.tg_bloquear_truncate();

INSERT INTO integridade_pendencias (tabela, registro_id, regra)
SELECT 'laudo_linhas', ll.id, 'linha ligada a estrutura de outro laudo'
  FROM laudo_linhas ll JOIN laudo_estruturas le ON le.id = ll.laudo_estrutura_id WHERE le.laudo_id <> ll.laudo_id
UNION ALL
SELECT 'marina_propostas', p.id, 'sugestão ligada a estrutura ou linha de outro laudo'
  FROM marina_propostas p
 WHERE EXISTS (SELECT 1 FROM laudo_estruturas e WHERE e.id IN (p.estrutura_id, p.ref_estrutura_id) AND e.laudo_id <> p.laudo_id)
    OR EXISTS (SELECT 1 FROM laudo_linhas l WHERE l.id IN (p.linha_id, p.ref_linha_id) AND l.laudo_id <> p.laudo_id);

INSERT INTO versao_banco (versao, descricao) VALUES (15, 'Auditoria da V014: identidade de laudo assinado travada mesmo desativado; situação só pela função com permissão, motivo e registro; concorrência; pendências de integridade.');
