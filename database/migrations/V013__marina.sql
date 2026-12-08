-- =====================================================================
-- Econcenter — V013 — Marina (assistente de voz da Dra.)
-- Pedido da cliente: 05/12/2026; especificação funcional: 07/12/2026 (docs/marina/ESPECIFICACAO.md);
-- especificação técnica: 08/12/2026 (docs/marina/ESPECIFICACAO-TECNICA.md). Liberada pelo Adalberto em 08/12/2026.
-- Testada sobre V001–V012 em PostgreSQL 16 (08/12/2026).
-- Referências estáveis (Esp. técnica §12): as sugestões apontam para laudo_linhas.id e laudo_estruturas.id;
-- a posição na tela (1, 2, 3…) é só para falar e mostrar. Os textos (alvo_texto…) ficam como apoio/legibilidade.
--
-- 1) Sugestões da Marina = mudança PROVISÓRIA (como um branch do Git).
--    O celular ou o PC gravam em marina_propostas (situacao = 'pendente').
--    O aviso econ_mudancas faz o PC mostrar a sugestão em amarelo na hora.
--    Só quando a Dra. confirma, o app aplica em laudo_linhas (permanente) e marca 'confirmada'.
--    Na mesma transação: Desfazer = 'descartada'. Nada é apagado.
-- 2) O que a Marina aprende:
--    - frases e conclusões novas da Dra. entram nas tabelas de sempre, com origem = 'marina';
--    - "quando eu disser X é Y" fica em marina_apelidos;
--    - frases mais usadas ficam em marina_frase_usos.
-- 3) Celular da Dra.: aparelhos autorizados (o celular fala com o servidor pelo serviço na nuvem).
-- =====================================================================
SET search_path = econ, public;

-- ---------------------------------------------------------------------
-- Origem das frases e conclusões (arquivo da Dra., cadastrada na tela, ensinada à Marina)
-- ---------------------------------------------------------------------
ALTER TABLE estrutura_frases  ADD COLUMN origem text NOT NULL DEFAULT 'arquivo' CHECK (origem IN ('arquivo', 'tela', 'marina'));
ALTER TABLE conclusoes_modelo ADD COLUMN origem text NOT NULL DEFAULT 'arquivo' CHECK (origem IN ('arquivo', 'tela', 'marina'));

-- ---------------------------------------------------------------------
-- Celulares autorizados
-- ---------------------------------------------------------------------
CREATE SEQUENCE seq_celulares START WITH 0 MINVALUE 0;
CREATE TABLE celulares (
    id              bigint PRIMARY KEY DEFAULT nextval('seq_celulares'),
    codigo          text GENERATED ALWAYS AS ('CEL-' || lpad(id::text, 6, '0')) STORED UNIQUE,
    usuario_id      bigint NOT NULL REFERENCES usuarios (id) ON DELETE RESTRICT,
    nome            text NOT NULL CHECK (length(btrim(nome)) BETWEEN 1 AND 60),   -- "Celular da Dra."
    token_hash      text NOT NULL,                      -- só o hash; o token fica no celular
    ultimo_acesso   timestamptz,
    ativo           boolean NOT NULL DEFAULT true,
    criado_em       timestamptz NOT NULL DEFAULT now(),
    criado_por      bigint REFERENCES usuarios (id) ON DELETE RESTRICT,
    atualizado_em   timestamptz NOT NULL DEFAULT now(),
    atualizado_por  bigint REFERENCES usuarios (id) ON DELETE RESTRICT,
    desativado_em   timestamptz,
    desativado_por  bigint REFERENCES usuarios (id) ON DELETE RESTRICT,
    versao_linha    integer NOT NULL DEFAULT 1
);

-- ---------------------------------------------------------------------
-- Sugestões (provisórias) da Marina para um laudo
-- ---------------------------------------------------------------------
CREATE SEQUENCE seq_marina_propostas START WITH 0 MINVALUE 0;
CREATE TABLE marina_propostas (
    id              bigint PRIMARY KEY DEFAULT nextval('seq_marina_propostas'),
    codigo          text GENERATED ALWAYS AS ('MZ-' || lpad(id::text, 6, '0')) STORED UNIQUE,
    laudo_id        bigint NOT NULL REFERENCES laudos (id) ON DELETE RESTRICT,
    origem          text NOT NULL CHECK (origem IN ('pc', 'celular', 'agenda')),
    celular_id      bigint REFERENCES celulares (id) ON DELETE RESTRICT,
    tipo            text NOT NULL CHECK (tipo IN ('incluir', 'trocar', 'tirar', 'tirar_estrutura', 'normal', 'conclusao', 'incluir_estrutura', 'restaurar',
                                                   'mover', 'trocar_pos', 'mover_estrutura', 'trocar_estruturas', 'ordenar_estruturas')),
    estrutura       text,                                -- nome da estrutura no laudo
    estrutura_id    bigint REFERENCES laudo_estruturas (id) ON DELETE RESTRICT,   -- id estável da estrutura
    linha_id        bigint REFERENCES laudo_linhas (id) ON DELETE RESTRICT,       -- id estável da linha alvo
    ref_linha_id    bigint REFERENCES laudo_linhas (id) ON DELETE RESTRICT,       -- mover: antes/depois desta; trocar_pos: troca com esta; incluir: depois desta
    ref_estrutura_id bigint REFERENCES laudo_estruturas (id) ON DELETE RESTRICT,  -- mover_estrutura: antes/depois desta; trocar_estruturas: troca com esta
    destino         text CHECK (destino IN ('antes', 'apos', 'inicio', 'fim')),   -- mudança de lugar (nunca número de posição)
    ordem           jsonb,                               -- ordenar_estruturas (desfazer): lista de laudo_estruturas.id na ordem de antes
    alvo_texto      text,                                -- linha que será trocada/tirada (texto com {cN})
    apos_texto      text,                                -- 'incluir' depois desta linha ("depois da linha 5 escreve …")
    posicao_apos    text,                                -- 'incluir_estrutura': depois de qual estrutura ('inicio' = no começo)
    restaura_id     bigint REFERENCES marina_propostas (id) ON DELETE RESTRICT,   -- 'restaurar': volta ao que havia antes desta
    nova            jsonb,                               -- {"t": "...{c1}...", "c": [campos], "v": {"c1": "1,2"}}
    linhas          jsonb,                               -- para 'normal': lista de linhas do modelo
    modo            text CHECK (modo IN ('auto', 'trocar', 'acrescentar')),
    falado          text,                                -- o que a Dra. disse
    forma           text NOT NULL DEFAULT 'texto' CHECK (forma IN ('voz', 'texto', 'clique')),
    frase_id        bigint REFERENCES estrutura_frases (id) ON DELETE RESTRICT,
    conclusao_id    bigint REFERENCES conclusoes_modelo (id) ON DELETE RESTRICT,
    texto_novo      boolean NOT NULL DEFAULT false,      -- texto que não veio da biblioteca (pode ser ensinado)
    situacao        text NOT NULL DEFAULT 'pendente' CHECK (situacao IN ('pendente', 'confirmada', 'rejeitada', 'desfeita')),
    editada         boolean NOT NULL DEFAULT false,      -- a Dra. editou o texto antes de decidir (estado 'editada' do histórico)
    decidido_em     timestamptz,
    decidido_por    bigint REFERENCES usuarios (id) ON DELETE RESTRICT,
    ensinada        boolean NOT NULL DEFAULT false,      -- "Confirmar e ensinar à Marina"
    ativo           boolean NOT NULL DEFAULT true,
    criado_em       timestamptz NOT NULL DEFAULT now(),
    criado_por      bigint REFERENCES usuarios (id) ON DELETE RESTRICT,
    atualizado_em   timestamptz NOT NULL DEFAULT now(),
    atualizado_por  bigint REFERENCES usuarios (id) ON DELETE RESTRICT,
    desativado_em   timestamptz,
    desativado_por  bigint REFERENCES usuarios (id) ON DELETE RESTRICT,
    versao_linha    integer NOT NULL DEFAULT 1,
    CHECK (tipo NOT IN ('incluir', 'trocar', 'conclusao') OR nova IS NOT NULL),
    CHECK (tipo <> 'restaurar' OR linhas IS NOT NULL),
    CHECK (tipo NOT IN ('trocar', 'tirar') OR alvo_texto IS NOT NULL OR linha_id IS NOT NULL),
    CHECK (tipo NOT IN ('mover', 'mover_estrutura') OR destino IS NOT NULL),
    CHECK (tipo NOT IN ('mover', 'mover_estrutura') OR destino IN ('inicio', 'fim') OR ref_linha_id IS NOT NULL OR ref_estrutura_id IS NOT NULL),
    CHECK (tipo <> 'mover' OR linha_id IS NOT NULL OR alvo_texto IS NOT NULL),
    CHECK (tipo <> 'trocar_pos' OR (linha_id IS NOT NULL AND ref_linha_id IS NOT NULL AND linha_id <> ref_linha_id)),
    CHECK (tipo <> 'trocar_estruturas' OR (estrutura_id IS NOT NULL AND ref_estrutura_id IS NOT NULL AND estrutura_id <> ref_estrutura_id)),
    CHECK (tipo <> 'ordenar_estruturas' OR jsonb_typeof(ordem) = 'array'),
    CHECK ((situacao = 'pendente') = (decidido_em IS NULL))
);
CREATE INDEX ix_marina_propostas_pendentes ON marina_propostas (laudo_id, id) WHERE situacao = 'pendente' AND ativo;

-- Sugestão decidida não muda mais (o histórico fica como foi)
CREATE FUNCTION econ.tg_marina_proposta_decidida() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF OLD.situacao <> 'pendente' THEN
        RAISE EXCEPTION 'Esta sugestão da Marina já foi %.', OLD.situacao USING ERRCODE = 'check_violation';
    END IF;
    IF NEW.situacao <> 'pendente' THEN
        NEW.decidido_em  := coalesce(NEW.decidido_em, now());
        NEW.decidido_por := coalesce(NEW.decidido_por, econ.usuario_atual());
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER tg_20_decidida BEFORE UPDATE ON marina_propostas
    FOR EACH ROW EXECUTE FUNCTION econ.tg_marina_proposta_decidida();

-- Só aceita sugestão para laudo que ainda não foi assinado
CREATE FUNCTION econ.tg_marina_proposta_laudo_aberto() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF EXISTS (SELECT 1 FROM laudos WHERE id = NEW.laudo_id AND status IN ('assinado', 'entregue')) THEN
        RAISE EXCEPTION 'O laudo já foi assinado. Para mudar, a Dra. precisa reabrir (retificar).' USING ERRCODE = 'check_violation';
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER tg_15_laudo_aberto BEFORE INSERT ON marina_propostas
    FOR EACH ROW EXECUTE FUNCTION econ.tg_marina_proposta_laudo_aberto();

-- ---------------------------------------------------------------------
-- §13 Histórico de cada passo (imutável): propor, editar, confirmar, rejeitar, desfazer, reabrir,
-- restaurar, revisar estrutura, conflito, confirmar exame, imprimir
-- ---------------------------------------------------------------------
CREATE SEQUENCE seq_marina_historico START WITH 0 MINVALUE 0;
CREATE TABLE marina_historico (
    id              bigint PRIMARY KEY DEFAULT nextval('seq_marina_historico'),
    laudo_id        bigint NOT NULL REFERENCES laudos (id) ON DELETE RESTRICT,
    proposta_id     bigint REFERENCES marina_propostas (id) ON DELETE RESTRICT,
    acao            text NOT NULL CHECK (acao IN ('propor', 'editar', 'confirmar', 'rejeitar', 'desfazer', 'reabrir', 'restaurar', 'revisar', 'conflito', 'finalizar', 'imprimir', 'fila_impressao')),
    estrutura       text,
    texto           text,                                -- texto da sugestão (ou da observação)
    antes           jsonb,                               -- conteúdo anterior (linhas da estrutura ou conclusão), guardado ao confirmar
    onde            text NOT NULL CHECK (onde IN ('pc', 'celular', 'agenda')),
    forma           text NOT NULL CHECK (forma IN ('voz', 'texto', 'clique')),
    celular_id      bigint REFERENCES celulares (id) ON DELETE RESTRICT,
    em              timestamptz NOT NULL DEFAULT now(),
    por             bigint REFERENCES usuarios (id) ON DELETE RESTRICT DEFAULT econ.usuario_atual(),
    ativo           boolean NOT NULL DEFAULT true
);
CREATE INDEX ix_marina_historico ON marina_historico (laudo_id, id);
-- histórico não muda depois de gravado
CREATE FUNCTION econ.tg_marina_historico_imutavel() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'O histórico da Marina não pode ser alterado.' USING ERRCODE = 'check_violation';
END $$;
CREATE TRIGGER tg_20_imutavel BEFORE UPDATE ON marina_historico FOR EACH ROW EXECUTE FUNCTION econ.tg_marina_historico_imutavel();

-- §17 Estrutura revisada pela Dra. (não finaliza o exame); mudou depois → perde a marca (o app limpa)
ALTER TABLE laudo_estruturas ADD COLUMN revisada_em timestamptz;
ALTER TABLE laudo_estruturas ADD COLUMN revisada_por bigint REFERENCES usuarios (id) ON DELETE RESTRICT;

-- §19 Impressão: só depois da confirmação final; estados sem dizer "impresso" quando só foi enviado.
-- "Imprimir no PC" (pedido de 08/12): o laudo fica NA FILA do PC; qualquer usuário com a permissão ld_enviar
-- imprime (na_fila → solicitado → enviado → concluido/falhou) ou tira da fila (retirado).
-- "Imprimir no celular" e "PDF" usam o mesmo PdfLaudo do PC; ficam registrados com saida = 'celular' / 'pdf'.
CREATE SEQUENCE seq_laudo_impressoes START WITH 0 MINVALUE 0;
CREATE TABLE laudo_impressoes (
    id              bigint PRIMARY KEY DEFAULT nextval('seq_laudo_impressoes'),
    codigo          text GENERATED ALWAYS AS ('IMP-' || lpad(id::text, 6, '0')) STORED UNIQUE,
    laudo_id        bigint NOT NULL REFERENCES laudos (id) ON DELETE RESTRICT,
    saida           text NOT NULL DEFAULT 'impressora' CHECK (saida IN ('impressora', 'celular', 'pdf')),
    pedido_em       text NOT NULL DEFAULT 'pc' CHECK (pedido_em IN ('pc', 'celular')),
    impressora      text,                                -- nome da impressora da rede (nunca IP na tela); vazio enquanto está na fila
    estado          text NOT NULL DEFAULT 'preparado' CHECK (estado IN ('na_fila', 'preparado', 'solicitado', 'enviado', 'concluido', 'falhou', 'retirado')),
    detalhe         text,
    ativo           boolean NOT NULL DEFAULT true,
    criado_em       timestamptz NOT NULL DEFAULT now(),
    criado_por      bigint REFERENCES usuarios (id) ON DELETE RESTRICT,
    atualizado_em   timestamptz NOT NULL DEFAULT now(),
    atualizado_por  bigint REFERENCES usuarios (id) ON DELETE RESTRICT,
    desativado_em   timestamptz,
    desativado_por  bigint REFERENCES usuarios (id) ON DELETE RESTRICT,
    versao_linha    integer NOT NULL DEFAULT 1,
    CHECK (saida <> 'impressora' OR estado IN ('na_fila', 'retirado', 'preparado') OR impressora IS NOT NULL),
    CHECK (saida = 'impressora' OR estado NOT IN ('na_fila', 'retirado'))
);
CREATE INDEX ix_laudo_impressoes ON laudo_impressoes (laudo_id, id);
-- um laudo só entra uma vez na fila do PC
CREATE UNIQUE INDEX ux_laudo_impressoes_fila ON laudo_impressoes (laudo_id) WHERE estado = 'na_fila' AND ativo;
CREATE FUNCTION econ.tg_impressao_so_confirmado() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM laudos WHERE id = NEW.laudo_id AND status IN ('pronto', 'com_medica', 'assinado', 'entregue')) THEN
        RAISE EXCEPTION 'O laudo só pode ser impresso depois que a médica confirmar o exame.' USING ERRCODE = 'check_violation';
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER tg_15_so_confirmado BEFORE INSERT ON laudo_impressoes FOR EACH ROW EXECUTE FUNCTION econ.tg_impressao_so_confirmado();

-- ---------------------------------------------------------------------
-- Aprendizado
-- ---------------------------------------------------------------------
CREATE SEQUENCE seq_marina_apelidos START WITH 0 MINVALUE 0;
CREATE TABLE marina_apelidos (            -- "quando eu disser fígado brilhante, é esteatose leve"
    id              bigint PRIMARY KEY DEFAULT nextval('seq_marina_apelidos'),
    usuario_id      bigint NOT NULL REFERENCES usuarios (id) ON DELETE RESTRICT,
    chave           text NOT NULL,            -- palavras normalizadas e ordenadas
    falado          text NOT NULL,            -- como a Dra. falou
    frase_id        bigint REFERENCES estrutura_frases (id) ON DELETE RESTRICT,
    conclusao_id    bigint REFERENCES conclusoes_modelo (id) ON DELETE RESTRICT,
    usos            integer NOT NULL DEFAULT 0,
    ativo           boolean NOT NULL DEFAULT true,       -- "Esquecer" = desativar
    criado_em       timestamptz NOT NULL DEFAULT now(),
    criado_por      bigint REFERENCES usuarios (id) ON DELETE RESTRICT,
    atualizado_em   timestamptz NOT NULL DEFAULT now(),
    atualizado_por  bigint REFERENCES usuarios (id) ON DELETE RESTRICT,
    desativado_em   timestamptz,
    desativado_por  bigint REFERENCES usuarios (id) ON DELETE RESTRICT,
    versao_linha    integer NOT NULL DEFAULT 1,
    CHECK ((frase_id IS NULL) <> (conclusao_id IS NULL))
);
CREATE UNIQUE INDEX ux_marina_apelidos ON marina_apelidos (usuario_id, chave) WHERE ativo;

CREATE SEQUENCE seq_marina_frase_usos START WITH 0 MINVALUE 0;
CREATE TABLE marina_frase_usos (          -- quais frases a Dra. mais usa (a Marina prefere essas)
    id              bigint PRIMARY KEY DEFAULT nextval('seq_marina_frase_usos'),
    usuario_id      bigint NOT NULL REFERENCES usuarios (id) ON DELETE RESTRICT,
    frase_id        bigint NOT NULL REFERENCES estrutura_frases (id) ON DELETE RESTRICT,
    usos            integer NOT NULL DEFAULT 0,
    ultimo_uso      timestamptz,
    ativo           boolean NOT NULL DEFAULT true,
    criado_em       timestamptz NOT NULL DEFAULT now(),
    criado_por      bigint REFERENCES usuarios (id) ON DELETE RESTRICT,
    atualizado_em   timestamptz NOT NULL DEFAULT now(),
    atualizado_por  bigint REFERENCES usuarios (id) ON DELETE RESTRICT,
    desativado_em   timestamptz,
    desativado_por  bigint REFERENCES usuarios (id) ON DELETE RESTRICT,
    versao_linha    integer NOT NULL DEFAULT 1
);
CREATE UNIQUE INDEX ux_marina_frase_usos ON marina_frase_usos (usuario_id, frase_id);

-- Conta um uso sem ON CONFLICT (regra do projeto: UPDATE primeiro, INSERT só se não achou)
CREATE FUNCTION econ.marina_contar_uso(p_frase_id bigint) RETURNS void LANGUAGE plpgsql AS $$
BEGIN
    UPDATE marina_frase_usos SET usos = usos + 1, ultimo_uso = now()
     WHERE usuario_id = econ.usuario_atual() AND frase_id = p_frase_id;
    IF NOT FOUND THEN
        INSERT INTO marina_frase_usos (usuario_id, frase_id, usos, ultimo_uso) VALUES (econ.usuario_atual(), p_frase_id, 1, now());
    END IF;
END $$;

-- Fila de impressão do PC (para qualquer usuário com ld_enviar), mais antigo primeiro
CREATE VIEW vw_fila_impressao AS
SELECT i.id, i.codigo, i.laudo_id, l.codigo AS laudo_codigo, i.pedido_em, i.criado_em, i.criado_por, i.versao_linha
  FROM laudo_impressoes i
  JOIN laudos l ON l.id = i.laudo_id
 WHERE i.estado = 'na_fila' AND i.ativo
 ORDER BY i.criado_em, i.id;

-- Sugestões pendentes de um laudo, na ordem em que chegaram (o PC e o celular leem daqui)
CREATE VIEW vw_marina_pendentes AS
SELECT p.id, p.codigo, p.laudo_id, l.codigo AS laudo_codigo, p.origem, p.tipo, p.estrutura, p.estrutura_id, p.linha_id, p.ref_linha_id,
       p.ref_estrutura_id, p.destino, p.ordem, p.alvo_texto, p.nova, p.linhas, p.modo,
       p.falado, p.texto_novo, p.criado_em, p.versao_linha
  FROM marina_propostas p
  JOIN laudos l ON l.id = p.laudo_id
 WHERE p.situacao = 'pendente' AND p.ativo
 ORDER BY p.laudo_id, p.id;

-- ---------------------------------------------------------------------
-- Triggers padrão
-- ---------------------------------------------------------------------
DO $$
DECLARE t text;
BEGIN
    FOREACH t IN ARRAY ARRAY['celulares', 'marina_propostas', 'marina_apelidos', 'marina_frase_usos', 'laudo_impressoes']
    LOOP
        EXECUTE format('CREATE TRIGGER tg_00_bloquear_delete BEFORE DELETE ON econ.%I FOR EACH ROW EXECUTE FUNCTION econ.tg_bloquear_delete()', t);
        EXECUTE format('CREATE TRIGGER tg_00_bloquear_truncate BEFORE TRUNCATE ON econ.%I FOR EACH STATEMENT EXECUTE FUNCTION econ.tg_bloquear_truncate()', t);
        EXECUTE format('CREATE TRIGGER tg_10_controle_linha BEFORE INSERT OR UPDATE ON econ.%I FOR EACH ROW EXECUTE FUNCTION econ.tg_controle_linha()', t);
        EXECUTE format('CREATE TRIGGER tg_90_auditoria AFTER INSERT OR UPDATE ON econ.%I FOR EACH ROW EXECUTE FUNCTION econ.tg_auditoria()', t);
        EXECUTE format('CREATE TRIGGER tg_95_notificar AFTER INSERT OR UPDATE ON econ.%I FOR EACH ROW EXECUTE FUNCTION econ.tg_notificar()', t);
    END LOOP;
END $$;

-- ---------------------------------------------------------------------
-- histórico: só bloqueio de exclusão, auditoria e aviso em tempo real (é imutável, sem controle de linha)
CREATE TRIGGER tg_00_bloquear_delete BEFORE DELETE ON econ.marina_historico FOR EACH ROW EXECUTE FUNCTION econ.tg_bloquear_delete();
CREATE TRIGGER tg_00_bloquear_truncate BEFORE TRUNCATE ON econ.marina_historico FOR EACH STATEMENT EXECUTE FUNCTION econ.tg_bloquear_truncate();
CREATE TRIGGER tg_95_notificar AFTER INSERT ON econ.marina_historico FOR EACH ROW EXECUTE FUNCTION econ.tg_notificar();

-- ---------------------------------------------------------------------
-- Permissões e acesso
-- ---------------------------------------------------------------------
INSERT INTO permissoes (chave, grupo, descricao, ordem) VALUES ('marina_usar', 'Laudos', 'Usar a Marina (voz) no PC e no celular', 28);
INSERT INTO perfil_permissoes (perfil_id, permissao_chave, permitido)
SELECT id, 'marina_usar', true FROM perfis WHERE nome IN ('Administrador', 'Médica');

DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'econcenter_app') THEN
        GRANT SELECT, INSERT, UPDATE ON econ.celulares, econ.marina_propostas, econ.marina_apelidos, econ.marina_frase_usos, econ.laudo_impressoes TO econcenter_app;
        GRANT SELECT, INSERT ON econ.marina_historico TO econcenter_app;
        GRANT SELECT ON econ.vw_marina_pendentes, econ.vw_fila_impressao TO econcenter_app;
        GRANT USAGE, SELECT ON SEQUENCE econ.seq_celulares, econ.seq_marina_propostas, econ.seq_marina_apelidos, econ.seq_marina_frase_usos, econ.seq_marina_historico, econ.seq_laudo_impressoes TO econcenter_app;
        GRANT EXECUTE ON FUNCTION econ.marina_contar_uso(bigint) TO econcenter_app;
    END IF;
END $$;

INSERT INTO versao_banco (versao, descricao) VALUES (13, 'Marina: sugestões provisórias (com ids estáveis e mudança de lugar), histórico, revisão por estrutura, fila de impressão do PC, aprendizado e celular da Dra.');
