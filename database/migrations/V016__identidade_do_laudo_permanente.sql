-- =====================================================================
-- Econcenter — V016 — Segunda auditoria hostil (V015), 17/12/2026
-- P0  A identidade do laudo (paciente, atendimento, exame) fica travada PARA SEMPRE depois da primeira vez que o
--     laudo sai do rascunho — inclusive durante uma retificação. Antes a trava olhava a situação atual, e um laudo
--     assinado e reaberto voltava a aceitar troca de paciente pela cascata.
--     Paciente errado num laudo nunca assinado: desativar e fazer outro. Num laudo assinado: retificar não troca o
--     paciente; isso vira cancelamento formal (parte C do plano).
-- As permissões dos papéis (atributos explícitos, EXECUTE fora de PUBLIC) ficam em papeis_e_permissoes.sql.
-- Testada sobre V001–V015 em PostgreSQL 16 (17/12/2026).
-- =====================================================================
SET search_path = econ, public;

ALTER TABLE laudos ADD COLUMN identidade_travada boolean NOT NULL DEFAULT false;
UPDATE laudos l SET identidade_travada = true
 WHERE l.status <> 'rascunho' OR l.pronto_em IS NOT NULL OR l.assinado_em IS NOT NULL
    OR EXISTS (SELECT 1 FROM laudo_versoes v WHERE v.laudo_id = l.id AND v.motivo IN ('pronto', 'assinado'))
    OR EXISTS (SELECT 1 FROM laudo_transicoes t WHERE t.laudo_id = l.id AND t.de = 'rascunho');

CREATE OR REPLACE FUNCTION econ.tg_cadeia_travada_atendimento() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.paciente_id IS DISTINCT FROM OLD.paciente_id
       AND EXISTS (SELECT 1 FROM laudos WHERE atendimento_id = OLD.id AND identidade_travada) THEN
        RAISE EXCEPTION 'Este atendimento tem laudo que já ficou pronto: o paciente não pode ser trocado, nem reabrindo.'
            USING ERRCODE = 'check_violation', HINT = 'ECON-LAU-03';
    END IF;
    RETURN NEW;
END $$;

CREATE OR REPLACE FUNCTION econ.tg_cadeia_travada_exame() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF (NEW.atendimento_id, NEW.paciente_id, NEW.exame_id, NEW.exame_avulso_nome)
       IS DISTINCT FROM (OLD.atendimento_id, OLD.paciente_id, OLD.exame_id, OLD.exame_avulso_nome)
       AND EXISTS (SELECT 1 FROM laudos WHERE atendimento_exame_id = OLD.id AND identidade_travada) THEN
        RAISE EXCEPTION 'Este exame tem laudo que já ficou pronto: o exame e o atendimento não podem ser trocados, nem reabrindo.'
            USING ERRCODE = 'check_violation', HINT = 'ECON-LAU-03';
    END IF;
    RETURN NEW;
END $$;

CREATE OR REPLACE FUNCTION econ.tg_laudo_conteudo_travado() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    -- identidade: travada para sempre depois da primeira saída do rascunho (nem retificação muda)
    IF OLD.identidade_travada
       AND ((NEW.atendimento_exame_id, NEW.atendimento_id, NEW.paciente_id, NEW.id_publico)
            IS DISTINCT FROM (OLD.atendimento_exame_id, OLD.atendimento_id, OLD.paciente_id, OLD.id_publico)
            OR NOT NEW.identidade_travada) THEN
        RAISE EXCEPTION 'Este laudo já ficou pronto uma vez: paciente, atendimento e exame não mudam mais.'
            USING ERRCODE = 'check_violation', HINT = 'ECON-LAU-03';
    END IF;
    -- conteúdo: só em elaboração
    IF OLD.status <> 'rascunho'
       AND (NEW.usa_estrutura, NEW.titulo, NEW.linha_tecnica, NEW.rodape, NEW.impressao_diagnostica, NEW.observacoes, NEW.modelo_id,
            NEW.texto_final, NEW.atendimento_exame_id, NEW.atendimento_id, NEW.paciente_id, NEW.id_publico)
           IS DISTINCT FROM
           (OLD.usa_estrutura, OLD.titulo, OLD.linha_tecnica, OLD.rodape, OLD.impressao_diagnostica, OLD.observacoes, OLD.modelo_id,
            OLD.texto_final, OLD.atendimento_exame_id, OLD.atendimento_id, OLD.paciente_id, OLD.id_publico) THEN
        RAISE EXCEPTION 'Este laudo não está em elaboração: o conteúdo só muda depois de reabrir.'
            USING ERRCODE = 'check_violation', HINT = 'ECON-LAU-04';
    END IF;
    IF NEW.ativo IS DISTINCT FROM OLD.ativo AND OLD.status IN ('assinado', 'entregue') THEN
        RAISE EXCEPTION 'Laudo assinado não é desativado. Para corrigir, retifique.'
            USING ERRCODE = 'check_violation', HINT = 'ECON-LAU-04';
    END IF;
    RETURN NEW;
END $$;

-- A função de mudança de situação passa a travar a identidade na primeira saída do rascunho
CREATE OR REPLACE FUNCTION econ.laudo_mudar_situacao(p_laudo bigint, p_para text, p_motivo text DEFAULT NULL, p_versao integer DEFAULT NULL)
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
        status             = p_para,
        identidade_travada = identidade_travada OR v_de = 'rascunho',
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

INSERT INTO versao_banco (versao, descricao) VALUES (16, 'Identidade do laudo (paciente, atendimento, exame) travada para sempre depois da primeira saída do rascunho, inclusive retificando.');
