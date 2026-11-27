-- =====================================================================
-- V011 — Imagem de fundo da tela de login (Configurações › Aparência)
--   Fica junto com os dados da clínica (linha única econ.clinica), como a logo.
--   A auditoria não guarda o conteúdo da imagem (nem da logo): só que mudou.
-- =====================================================================
SET search_path = econ, public;

ALTER TABLE clinica
    ADD COLUMN fundo_login      bytea,
    ADD COLUMN fundo_login_tipo text,
    ADD CONSTRAINT ck_clinica_fundo_login_tipo CHECK (fundo_login_tipo IS NULL OR fundo_login_tipo IN ('image/png', 'image/jpeg'));

CREATE OR REPLACE FUNCTION econ.tg_auditoria() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    v_acao  text := TG_OP;
    v_antes jsonb;
    v_depois jsonb := to_jsonb(NEW);
BEGIN
    IF TG_OP = 'UPDATE' THEN
        v_antes := to_jsonb(OLD);
        IF v_antes = v_depois THEN RETURN NEW; END IF;
        IF (v_antes ->> 'ativo') = 'true'  AND (v_depois ->> 'ativo') = 'false' THEN v_acao := 'DESATIVAR'; END IF;
        IF (v_antes ->> 'ativo') = 'false' AND (v_depois ->> 'ativo') = 'true'  THEN v_acao := 'REATIVAR';  END IF;
        -- guarda só as colunas que mudaram; imagens só como "mudou"
        SELECT jsonb_object_agg(k, CASE WHEN k IN ('logo', 'fundo_login') THEN to_jsonb('(imagem)'::text) ELSE v_antes -> k END),
               jsonb_object_agg(k, CASE WHEN k IN ('logo', 'fundo_login') THEN to_jsonb('(imagem)'::text) ELSE v_depois -> k END)
          INTO v_antes, v_depois
          FROM jsonb_object_keys(v_depois) k
         WHERE (v_antes -> k) IS DISTINCT FROM (v_depois -> k)
           AND k NOT IN ('atualizado_em','versao_linha','atualizado_por','senha_hash','segredo_cifrado');
        IF v_depois IS NULL THEN RETURN NEW; END IF;
    ELSE
        v_depois := v_depois - 'senha_hash' - 'segredo_cifrado' - 'logo' - 'fundo_login';
    END IF;

    INSERT INTO econ.auditoria (tabela, registro_id, acao, antes, depois, usuario_id, estacao)
    VALUES (TG_TABLE_NAME,
            coalesce(to_jsonb(NEW) ->> 'id', to_jsonb(NEW) ->> 'chave',
                     (to_jsonb(NEW) ->> 'perfil_id') || ':' || (to_jsonb(NEW) ->> 'permissao_chave')),
            v_acao, v_antes, v_depois, econ.usuario_atual(), econ.estacao_atual());
    RETURN NEW;
END $$;

INSERT INTO versao_banco (versao, descricao)
VALUES (11, 'Imagem de fundo da tela de login');
