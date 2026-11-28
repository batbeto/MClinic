-- =====================================================================
-- Econcenter — V004 — Mudanças aprovadas pela cliente (26/11/2026)
--   1. Nota fiscal fora do sistema (emitida manualmente) — nada é apagado
--   2. Financeiro: só receita e quantidade de atendimentos, com filtro de datas
--   3. Despesas: situação PAGO / EM ABERTO, editar e "excluir" (= desativar)
--   4. Laudo estruturado: modelos por exame, biblioteca de frases por estrutura
--      (palavras-chave da médica), campos de valor ($/#), escolhas, linhas que
--      podem ser desligadas só na impressão, considerações em qualquer ponto,
--      texto final guardado para comparar com laudos anteriores (sem imagens)
--   5. Área de imagens desligada (tabela "imagens" continua no banco)
-- Só acrescenta: nenhuma tabela ou coluna é removida, nenhum dado é apagado.
-- =====================================================================
SET search_path = econ, public;

-- =====================================================================
-- 1. NOTA FISCAL: deixa de existir no sistema
-- =====================================================================
ALTER TABLE permissoes ADD COLUMN ativo boolean NOT NULL DEFAULT true;
UPDATE permissoes SET ativo = false WHERE chave = 'fin_nf';
UPDATE perfil_permissoes SET permitido = false WHERE permissao_chave = 'fin_nf';
UPDATE permissoes SET descricao = 'Ver relatório (receita e atendimentos)' WHERE chave = 'fin_ver';
UPDATE permissoes SET descricao = 'Assinatura digital'                      WHERE chave = 'cfg_ass';
-- notas_fiscais e exames.custo_estimado continuam no banco, sem uso.
COMMENT ON TABLE  notas_fiscais         IS 'Sem uso desde V004: a clínica emite a NFS-e manualmente.';
COMMENT ON COLUMN exames.custo_estimado IS 'Sem uso desde V004: o financeiro mostra só receita e atendimentos.';

-- =====================================================================
-- 2. FINANCEIRO: receita e atendimentos (filtro de/até feito pelo app)
--    Conta como realizado: presente, em exame, aguardando laudo, concluído.
--    "dia" é a data local da clínica (Caicó/RN = America/Fortaleza).
-- =====================================================================
DROP VIEW vw_lucro_por_exame;

CREATE VIEW vw_receita_itens AS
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
   AND a.status IN ('presente','em_exame','aguardando_laudo','concluido');

CREATE VIEW vw_receita_por_dia AS
SELECT dia,
       count(DISTINCT atendimento_id) AS atendimentos,
       count(*)                       AS exames,
       sum(valor)                     AS receita
  FROM vw_receita_itens
 GROUP BY dia;

CREATE VIEW vw_receita_por_exame AS
SELECT date_trunc('month', dia)::date AS mes,
       exame,
       count(*)   AS quantidade,
       sum(valor) AS receita
  FROM vw_receita_itens
 GROUP BY 1, 2;

-- Filtro de/até qualquer (padrão do app: mês atual). Usa o índice de data_hora.
CREATE FUNCTION econ.receita_por_exame(p_de date, p_ate date)
RETURNS TABLE (exame text, quantidade bigint, receita numeric)
LANGUAGE sql STABLE AS $$
    SELECT exame, count(*), sum(valor)
      FROM econ.vw_receita_itens
     WHERE data_hora >= (p_de::timestamp AT TIME ZONE 'America/Fortaleza')
       AND data_hora <  ((p_ate + 1)::timestamp AT TIME ZONE 'America/Fortaleza')
     GROUP BY exame
     ORDER BY 3 DESC
$$;

CREATE FUNCTION econ.receita_resumo(p_de date, p_ate date)
RETURNS TABLE (atendimentos bigint, exames bigint, receita numeric)
LANGUAGE sql STABLE AS $$
    SELECT count(DISTINCT atendimento_id), count(*), coalesce(sum(valor), 0)
      FROM econ.vw_receita_itens
     WHERE data_hora >= (p_de::timestamp AT TIME ZONE 'America/Fortaleza')
       AND data_hora <  ((p_ate + 1)::timestamp AT TIME ZONE 'America/Fortaleza')
$$;

-- =====================================================================
-- 3. DESPESAS: situação PAGO / EM ABERTO
-- =====================================================================
ALTER TABLE despesas
    ADD COLUMN situacao text NOT NULL DEFAULT 'em_aberto' CHECK (situacao IN ('em_aberto', 'pago')),
    ADD COLUMN forma_pagamento text;
UPDATE despesas SET situacao = 'pago' WHERE pago_em IS NOT NULL;
CREATE INDEX ix_despesas_situacao ON despesas (situacao, vencimento) WHERE ativo;

-- Marcar "pago" preenche a data de pagamento; voltar para "em aberto" limpa.
CREATE FUNCTION econ.tg_despesa_situacao() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.situacao = 'pago' AND NEW.pago_em IS NULL THEN NEW.pago_em := current_date; END IF;
    IF NEW.situacao = 'em_aberto' THEN NEW.pago_em := NULL; END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER tg_20_despesa_situacao BEFORE INSERT OR UPDATE ON despesas
    FOR EACH ROW EXECUTE FUNCTION econ.tg_despesa_situacao();

-- =====================================================================
-- 4. LAUDO ESTRUTURADO
--
-- Sintaxe de campo dentro do texto de uma linha: {c1}, {c2}...
-- "campos" (jsonb) descreve cada um:
--   {"chave":"c1","rotulo":"Veia porta","tipo":"numero","unidade":"cm","vn":"até 1,2"}
--   {"chave":"c2","tipo":"escolha","opcoes":["direito","esquerdo"],"padrao":"direito"}
--   {"chave":"c3","tipo":"texto"}
-- Os arquivos da médica usam $ e # no lugar do campo: a importação converte.
-- =====================================================================
CREATE SEQUENCE seq_estruturas          START WITH 0 MINVALUE 0;
CREATE SEQUENCE seq_estrutura_frases    START WITH 0 MINVALUE 0;
CREATE SEQUENCE seq_exame_modelos       START WITH 0 MINVALUE 0;
CREATE SEQUENCE seq_modelo_linhas       START WITH 0 MINVALUE 0;
CREATE SEQUENCE seq_conclusoes_modelo   START WITH 0 MINVALUE 0;
CREATE SEQUENCE seq_laudo_linhas        START WITH 0 MINVALUE 0;
CREATE SEQUENCE seq_laudo_versoes       START WITH 0 MINVALUE 0;

CREATE FUNCTION econ.campos_validos(j jsonb) RETURNS boolean
    LANGUAGE sql IMMUTABLE AS $$
    SELECT jsonb_typeof(j) = 'array'
       AND NOT EXISTS (SELECT 1 FROM jsonb_array_elements(j) c
                        WHERE c ->> 'chave' IS NULL
                           OR coalesce(c ->> 'tipo', '') NOT IN ('numero', 'texto', 'escolha'))
$$;

-- Catálogo de estruturas (Fígado, Vesícula biliar, Rins...) — compartilhado entre exames
CREATE TABLE estruturas (
    id              bigint PRIMARY KEY DEFAULT nextval('seq_estruturas'),
    codigo          text GENERATED ALWAYS AS ('ES-' || lpad(id::text, 6, '0')) STORED UNIQUE,
    nome            text NOT NULL,
    ativo           boolean NOT NULL DEFAULT true,
    criado_em       timestamptz NOT NULL DEFAULT now(),
    criado_por      bigint,
    atualizado_em   timestamptz NOT NULL DEFAULT now(),
    atualizado_por  bigint,
    desativado_em   timestamptz,
    desativado_por  bigint,
    versao_linha    integer NOT NULL DEFAULT 1
);
CREATE UNIQUE INDEX ux_estruturas_nome ON estruturas (econ.sem_acento(nome)) WHERE ativo;

-- Biblioteca de frases de cada estrutura (os arquivos "Palavras-chave")
CREATE TABLE estrutura_frases (
    id                  bigint PRIMARY KEY DEFAULT nextval('seq_estrutura_frases'),
    codigo              text GENERATED ALWAYS AS ('FR-' || lpad(id::text, 6, '0')) STORED UNIQUE,
    estrutura_id        bigint NOT NULL REFERENCES estruturas (id) ON DELETE RESTRICT,
    grupo               text,                -- ex.: "Esteatose", "Ecotextura do parênquima"
    rotulo              text,                -- palavra-chave: "ESTEATOSE HEPÁTICA GRAU LEVE"
    texto               text NOT NULL,       -- com {c1}, {c2}...
    campos              jsonb NOT NULL DEFAULT '[]' CHECK (econ.campos_validos(campos)),
    conclusao_sugerida  text,                -- "(CONCLUSÃO: ...)" dos arquivos da médica
    ordem               integer NOT NULL DEFAULT 0,
    ativo               boolean NOT NULL DEFAULT true,
    criado_em           timestamptz NOT NULL DEFAULT now(),
    criado_por          bigint,
    atualizado_em       timestamptz NOT NULL DEFAULT now(),
    atualizado_por      bigint,
    desativado_em       timestamptz,
    desativado_por      bigint,
    versao_linha        integer NOT NULL DEFAULT 1
);
CREATE INDEX ix_estrutura_frases ON estrutura_frases (estrutura_id, ordem) WHERE ativo;
CREATE INDEX ix_estrutura_frases_busca ON estrutura_frases
    USING gin (econ.sem_acento(coalesce(rotulo, '') || ' ' || texto) public.gin_trgm_ops);

-- Uma palavra-chave pode aparecer em outras estruturas sem ser copiada (vínculo).
-- Editar a frase muda em todas; desvincular = ativo false (nada se apaga).
CREATE SEQUENCE seq_estrutura_frase_vinculos START WITH 0 MINVALUE 0;
CREATE TABLE estrutura_frase_vinculos (
    id              bigint PRIMARY KEY DEFAULT nextval('seq_estrutura_frase_vinculos'),
    estrutura_id    bigint NOT NULL REFERENCES estruturas (id) ON DELETE RESTRICT,
    frase_id        bigint NOT NULL REFERENCES estrutura_frases (id) ON DELETE RESTRICT,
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
CREATE UNIQUE INDEX ux_estrutura_frase_vinculos ON estrutura_frase_vinculos (estrutura_id, frase_id) WHERE ativo;

-- Palavras-chave de uma estrutura = próprias + vinculadas (o app usa esta view)
CREATE VIEW vw_frases_da_estrutura AS
SELECT f.estrutura_id, f.id AS frase_id, false AS vinculada, f.ordem
  FROM estrutura_frases f WHERE f.ativo
UNION ALL
SELECT v.estrutura_id, v.frase_id, true, 100000 + v.ordem
  FROM estrutura_frase_vinculos v JOIN estrutura_frases f ON f.id = v.frase_id AND f.ativo
 WHERE v.ativo;

-- Modelos de laudo de cada exame (ex.: Mamas → padrão, amamentação, prótese)
CREATE TABLE exame_modelos (
    id              bigint PRIMARY KEY DEFAULT nextval('seq_exame_modelos'),
    codigo          text GENERATED ALWAYS AS ('MD-' || lpad(id::text, 6, '0')) STORED UNIQUE,
    exame_id        bigint NOT NULL REFERENCES exames (id) ON DELETE RESTRICT,
    nome            text NOT NULL DEFAULT 'Padrão',
    padrao          boolean NOT NULL DEFAULT false,   -- modelo que abre por padrão no laudo
    titulo_laudo    text,                             -- "ULTRASSONOGRAFIA DO ABDOME TOTAL"
    linha_tecnica   text,                             -- "Exame realizado com transdutor convexo..."
    conclusao_normal text,
    rodape          text,                             -- "*Obrigado por referir este paciente."
    ordem           smallint NOT NULL DEFAULT 0,
    ativo           boolean NOT NULL DEFAULT true,
    criado_em       timestamptz NOT NULL DEFAULT now(),
    criado_por      bigint,
    atualizado_em   timestamptz NOT NULL DEFAULT now(),
    atualizado_por  bigint,
    desativado_em   timestamptz,
    desativado_por  bigint,
    versao_linha    integer NOT NULL DEFAULT 1
);
CREATE UNIQUE INDEX ux_exame_modelos_padrao ON exame_modelos (exame_id) WHERE padrao AND ativo;

-- As estruturas do exame passam a pertencer a um modelo e ao catálogo
ALTER TABLE exame_estruturas
    ADD COLUMN modelo_id       bigint REFERENCES exame_modelos (id) ON DELETE RESTRICT,
    ADD COLUMN estrutura_id    bigint REFERENCES estruturas (id) ON DELETE RESTRICT,
    ADD COLUMN titulo_impresso text;           -- vazio = nome em maiúsculas
CREATE INDEX ix_exame_estruturas_modelo ON exame_estruturas (modelo_id, ordem);

-- Linhas do modelo (o "laudo normal" de cada estrutura, com campos)
CREATE TABLE modelo_linhas (
    id                  bigint PRIMARY KEY DEFAULT nextval('seq_modelo_linhas'),
    exame_estrutura_id  bigint NOT NULL REFERENCES exame_estruturas (id) ON DELETE RESTRICT,
    frase_id            bigint REFERENCES estrutura_frases (id) ON DELETE RESTRICT,  -- veio da biblioteca
    texto               text NOT NULL,
    campos              jsonb NOT NULL DEFAULT '[]' CHECK (econ.campos_validos(campos)),
    impressa_padrao     boolean NOT NULL DEFAULT true,   -- false = linha opcional (vem desligada)
    revisar             boolean NOT NULL DEFAULT false,  -- importada com "a/b/c": virar escolha?
    ordem               integer NOT NULL DEFAULT 0,
    ativo               boolean NOT NULL DEFAULT true,
    criado_em           timestamptz NOT NULL DEFAULT now(),
    criado_por          bigint,
    atualizado_em       timestamptz NOT NULL DEFAULT now(),
    atualizado_por      bigint,
    desativado_em       timestamptz,
    desativado_por      bigint,
    versao_linha        integer NOT NULL DEFAULT 1
);
CREATE INDEX ix_modelo_linhas ON modelo_linhas (exame_estrutura_id, ordem) WHERE ativo;

-- Biblioteca de conclusões (arquivo CONCLUSÃO da médica)
CREATE TABLE conclusoes_modelo (
    id              bigint PRIMARY KEY DEFAULT nextval('seq_conclusoes_modelo'),
    codigo          text GENERATED ALWAYS AS ('CN-' || lpad(id::text, 6, '0')) STORED UNIQUE,
    exame_id        bigint REFERENCES exames (id) ON DELETE RESTRICT,   -- vazio = serve para todos
    texto           text NOT NULL,
    campos          jsonb NOT NULL DEFAULT '[]' CHECK (econ.campos_validos(campos)),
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
CREATE INDEX ix_conclusoes_busca ON conclusoes_modelo USING gin (econ.sem_acento(texto) public.gin_trgm_ops);

-- ---------------------------------------------------------------------
-- O laudo emitido
-- ---------------------------------------------------------------------
ALTER TABLE laudos
    ADD COLUMN modelo_id      bigint REFERENCES exame_modelos (id) ON DELETE RESTRICT,
    ADD COLUMN usa_estrutura  boolean NOT NULL DEFAULT true,  -- false = texto livre, sem estrutura
    ADD COLUMN titulo         text,
    ADD COLUMN linha_tecnica  text,
    ADD COLUMN rodape         text,
    ADD COLUMN texto_final    text;   -- laudo inteiro como saiu na impressão (comparações)
COMMENT ON COLUMN laudos.qtd_imagens_impressao IS 'Sem uso desde V004: as imagens são impressas pelo aparelho.';

ALTER TABLE laudo_estruturas
    ADD COLUMN impressa        boolean NOT NULL DEFAULT true,   -- desligar a estrutura só neste laudo
    ADD COLUMN adicional       boolean NOT NULL DEFAULT false,  -- incluída só neste laudo
    ADD COLUMN removida        boolean NOT NULL DEFAULT false,  -- incluída por engano e removida (não aparece nem imprime)
    ADD COLUMN titulo_impresso text;
-- reordenar estruturas sem conflito de ordem repetida durante a troca
ALTER TABLE laudo_estruturas DROP CONSTRAINT laudo_estruturas_laudo_id_ordem_key;
CREATE INDEX ix_laudo_estruturas ON laudo_estruturas (laudo_id, ordem);

-- Cada linha do laudo: frase do modelo/biblioteca, linha digitada ou consideração
CREATE TABLE laudo_linhas (
    id                  bigint PRIMARY KEY DEFAULT nextval('seq_laudo_linhas'),
    laudo_id            bigint NOT NULL REFERENCES laudos (id) ON DELETE RESTRICT,
    laudo_estrutura_id  bigint REFERENCES laudo_estruturas (id) ON DELETE RESTRICT, -- vazio = fora das estruturas
    posicao             text NOT NULL DEFAULT 'estrutura'
                        CHECK (posicao IN ('inicio', 'estrutura', 'antes_conclusao', 'conclusao', 'fim')),
    tipo                text NOT NULL DEFAULT 'frase'
                        CHECK (tipo IN ('frase', 'manual', 'consideracao')),
    modelo_linha_id     bigint REFERENCES modelo_linhas (id) ON DELETE RESTRICT,
    frase_id            bigint REFERENCES estrutura_frases (id) ON DELETE RESTRICT,
    texto_modelo        text NOT NULL DEFAULT '',                 -- com {c1}...
    campos              jsonb NOT NULL DEFAULT '[]' CHECK (econ.campos_validos(campos)),
    valores             jsonb NOT NULL DEFAULT '{}' CHECK (jsonb_typeof(valores) = 'object'),
    texto_final         text NOT NULL DEFAULT '',                 -- já preenchido
    impressa            boolean NOT NULL DEFAULT true,            -- false = não sai na impressão
    removida            boolean NOT NULL DEFAULT false,           -- linha incluída por engano (some da tela e da impressão)
    ordem               integer NOT NULL DEFAULT 0,
    criado_em           timestamptz NOT NULL DEFAULT now(),
    criado_por          bigint,
    atualizado_em       timestamptz NOT NULL DEFAULT now(),
    atualizado_por      bigint,
    versao_linha        integer NOT NULL DEFAULT 1,
    CHECK (posicao <> 'estrutura' OR laudo_estrutura_id IS NOT NULL)
);
CREATE INDEX ix_laudo_linhas ON laudo_linhas (laudo_id, laudo_estrutura_id, ordem);

-- Cada vez que o laudo fica pronto, é assinado ou retificado, o texto é guardado.
-- É isso que o "Comparar com exames anteriores" mostra (sem imagens).
CREATE TABLE laudo_versoes (
    id          bigint PRIMARY KEY DEFAULT nextval('seq_laudo_versoes'),
    laudo_id    bigint  NOT NULL REFERENCES laudos (id) ON DELETE RESTRICT,
    versao      integer NOT NULL,
    motivo      text    NOT NULL CHECK (motivo IN ('pronto', 'assinado', 'retificado')),
    texto_final text    NOT NULL,
    criado_em   timestamptz NOT NULL DEFAULT now(),
    criado_por  bigint REFERENCES usuarios (id) ON DELETE RESTRICT,
    UNIQUE (laudo_id, versao)
);
CREATE FUNCTION econ.tg_laudo_versao_imutavel() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'Versões de laudo não podem ser alteradas.' USING HINT = 'ECON-LAU-01';
END $$;
CREATE TRIGGER tg_05_imutavel BEFORE UPDATE ON laudo_versoes
    FOR EACH ROW EXECUTE FUNCTION econ.tg_laudo_versao_imutavel();

CREATE FUNCTION econ.tg_laudo_versao_autor() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    NEW.criado_por := coalesce(NEW.criado_por, econ.usuario_atual());
    NEW.versao := coalesce((SELECT max(versao) FROM econ.laudo_versoes WHERE laudo_id = NEW.laudo_id), 0) + 1;
    RETURN NEW;
END $$;
CREATE TRIGGER tg_10_autor BEFORE INSERT ON laudo_versoes
    FOR EACH ROW EXECUTE FUNCTION econ.tg_laudo_versao_autor();

-- Laudos anteriores do paciente (última versão de cada), para comparar
CREATE VIEW vw_laudos_anteriores AS
SELECT DISTINCT ON (l.id)
       p.id AS paciente_id, a.data_hora, coalesce(e.nome, ae.exame_avulso_nome) AS exame,
       ae.exame_id, l.id AS laudo_id, l.codigo AS laudo_codigo, v.versao, v.motivo, v.texto_final
  FROM laudo_versoes v
  JOIN laudos l              ON l.id = v.laudo_id AND l.ativo
  JOIN atendimento_exames ae ON ae.id = l.atendimento_exame_id
  JOIN atendimentos a        ON a.id = ae.atendimento_id
  JOIN pacientes p           ON p.id = a.paciente_id
  LEFT JOIN exames e         ON e.id = ae.exame_id
 ORDER BY l.id, v.versao DESC;

-- ---------------------------------------------------------------------
-- Triggers padrão (nunca apagar, quem fez, versão da linha, auditoria)
-- ---------------------------------------------------------------------
DO $$
DECLARE t text;
BEGIN
    FOREACH t IN ARRAY ARRAY['estruturas','estrutura_frases','estrutura_frase_vinculos','exame_modelos','modelo_linhas',
                             'conclusoes_modelo','laudo_linhas','laudo_versoes']
    LOOP
        EXECUTE format('CREATE TRIGGER tg_00_bloquear_delete BEFORE DELETE ON econ.%I
                        FOR EACH ROW EXECUTE FUNCTION econ.tg_bloquear_delete()', t);
        EXECUTE format('CREATE TRIGGER tg_00_bloquear_truncate BEFORE TRUNCATE ON econ.%I
                        FOR EACH STATEMENT EXECUTE FUNCTION econ.tg_bloquear_truncate()', t);
        IF t <> 'laudo_versoes' THEN
            EXECUTE format('CREATE TRIGGER tg_10_controle_linha BEFORE INSERT OR UPDATE ON econ.%I
                            FOR EACH ROW EXECUTE FUNCTION econ.tg_controle_linha()', t);
            EXECUTE format('CREATE TRIGGER tg_90_auditoria AFTER INSERT OR UPDATE ON econ.%I
                            FOR EACH ROW EXECUTE FUNCTION econ.tg_auditoria()', t);
        END IF;
    END LOOP;
    FOREACH t IN ARRAY ARRAY['estruturas','estrutura_frases','estrutura_frase_vinculos','exame_modelos','modelo_linhas','conclusoes_modelo','laudo_linhas']
    LOOP
        IF EXISTS (SELECT 1 FROM information_schema.columns
                    WHERE table_schema = 'econ' AND table_name = t AND column_name = 'criado_por') THEN
            EXECUTE format('ALTER TABLE econ.%I ADD CONSTRAINT fk_%s_criado_por FOREIGN KEY (criado_por) REFERENCES econ.usuarios (id) ON DELETE RESTRICT', t, t);
            EXECUTE format('ALTER TABLE econ.%I ADD CONSTRAINT fk_%s_atualizado_por FOREIGN KEY (atualizado_por) REFERENCES econ.usuarios (id) ON DELETE RESTRICT', t, t);
        END IF;
        IF EXISTS (SELECT 1 FROM information_schema.columns
                    WHERE table_schema = 'econ' AND table_name = t AND column_name = 'desativado_por') THEN
            EXECUTE format('ALTER TABLE econ.%I ADD CONSTRAINT fk_%s_desativado_por FOREIGN KEY (desativado_por) REFERENCES econ.usuarios (id) ON DELETE RESTRICT', t, t);
        END IF;
    END LOOP;
END $$;
CREATE TRIGGER tg_95_notificar AFTER INSERT OR UPDATE ON laudo_linhas
    FOR EACH ROW EXECUTE FUNCTION econ.tg_notificar();

-- ---------------------------------------------------------------------
-- Dados existentes: cada exame ganha o modelo "Padrão" e suas estruturas
-- (de V002) passam para ele, ligadas ao catálogo pelo nome.
-- A linha "Normal" antiga vira a primeira linha do modelo.
-- ---------------------------------------------------------------------
INSERT INTO exame_modelos (exame_id, nome, padrao, titulo_laudo, linha_tecnica, conclusao_normal, rodape)
SELECT e.id, 'Padrão', true,
       'ULTRASSONOGRAFIA ' || upper(e.nome),
       'Exame realizado com transdutor convexo multifrequencial de alta resolução.',
       coalesce(e.conclusao_normal, 'Exame ultrassonográfico dentro dos limites da normalidade.'),
       '*Obrigado por referir este paciente.'
  FROM exames e
 WHERE e.ativo AND NOT e.avulso
 ORDER BY e.id;

UPDATE exame_estruturas s SET modelo_id = m.id
  FROM exame_modelos m WHERE m.exame_id = s.exame_id AND m.padrao;

INSERT INTO estruturas (nome)
SELECT DISTINCT ON (econ.sem_acento(nome)) nome FROM exame_estruturas WHERE ativo ORDER BY econ.sem_acento(nome), id;

UPDATE exame_estruturas s SET estrutura_id = es.id
  FROM estruturas es WHERE econ.sem_acento(es.nome) = econ.sem_acento(s.nome);

INSERT INTO modelo_linhas (exame_estrutura_id, texto, ordem)
SELECT id, upper(left(texto_normal, 1)) || substr(texto_normal, 2), 1
  FROM exame_estruturas WHERE ativo AND texto_normal <> '' ORDER BY id;

-- =====================================================================
-- 5. IMAGENS: área desligada (tabela "imagens" e colunas continuam)
-- =====================================================================
INSERT INTO configuracoes (chave, valor, descricao)
SELECT 'imagens.habilitadas', 'false', 'Área de imagens desligada: as imagens são impressas direto pelo aparelho'
 WHERE NOT EXISTS (SELECT 1 FROM configuracoes WHERE chave = 'imagens.habilitadas');
UPDATE configuracoes SET valor = 'false' WHERE chave = 'imagens.habilitadas';
INSERT INTO configuracoes (chave, valor, descricao)
SELECT 'nfse.habilitada', 'false', 'Nota fiscal emitida manualmente, fora do sistema'
 WHERE NOT EXISTS (SELECT 1 FROM configuracoes WHERE chave = 'nfse.habilitada');
INSERT INTO configuracoes (chave, valor, descricao)
SELECT 'financeiro.fuso', 'America/Fortaleza', 'Fuso usado para agrupar a receita por dia'
 WHERE NOT EXISTS (SELECT 1 FROM configuracoes WHERE chave = 'financeiro.fuso');

INSERT INTO versao_banco (versao, descricao) VALUES (4, 'Laudo estruturado, financeiro por período, despesas, sem nota fiscal');
