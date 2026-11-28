-- =====================================================================
-- Econcenter — V001 — Estrutura inicial do banco (PostgreSQL 16+)
-- Executado SOMENTE pelo Implantador do Banco, dentro de uma transação.
--
-- Regras do projeto aplicadas aqui:
--   * Todo ID é bigint vindo de uma SEQUENCE que começa em 0 e sobe de 1 em 1.
--   * Todo cadastro tem código único legível: PREFIXO-000000 (coluna gerada).
--   * Nada é apagado: DELETE é bloqueado por trigger e por permissão.
--     "Excluir" = desativar (ativo = false, desativado_em, desativado_por).
--   * Chaves estrangeiras com ON DELETE RESTRICT.
--   * versao_linha para trava otimista (dois computadores editando o mesmo item).
--   * Alterações relevantes avisam os outros computadores via NOTIFY.
--   * Quem fez a alteração vem de: SET econ.usuario_id = '<id>' (o app define
--     isso ao abrir cada conexão).
-- =====================================================================

CREATE SCHEMA IF NOT EXISTS econ;
SET search_path = econ, public;

-- ---------------------------------------------------------------------
-- Controle de versão do banco (usado pelo Implantador para atualizar)
-- ---------------------------------------------------------------------
CREATE TABLE versao_banco (
    versao        integer PRIMARY KEY,
    descricao     text        NOT NULL,
    aplicada_em   timestamptz NOT NULL DEFAULT now(),
    aplicada_por  text        NOT NULL DEFAULT current_user
);

-- ---------------------------------------------------------------------
-- Sequences: todas começam em 0
-- ---------------------------------------------------------------------
CREATE SEQUENCE seq_perfis              START WITH 0 MINVALUE 0;
CREATE SEQUENCE seq_usuarios            START WITH 0 MINVALUE 0;
CREATE SEQUENCE seq_estacoes            START WITH 0 MINVALUE 0;
CREATE SEQUENCE seq_sessoes             START WITH 0 MINVALUE 0;
CREATE SEQUENCE seq_tentativas_login    START WITH 0 MINVALUE 0;
CREATE SEQUENCE seq_pacientes           START WITH 0 MINVALUE 0;
CREATE SEQUENCE seq_medicos             START WITH 0 MINVALUE 0;
CREATE SEQUENCE seq_convenios           START WITH 0 MINVALUE 0;
CREATE SEQUENCE seq_exames              START WITH 0 MINVALUE 0;
CREATE SEQUENCE seq_exame_estruturas    START WITH 0 MINVALUE 0;
CREATE SEQUENCE seq_convenio_precos     START WITH 0 MINVALUE 0;
CREATE SEQUENCE seq_horarios_trabalho   START WITH 0 MINVALUE 0;
CREATE SEQUENCE seq_excecoes_agenda     START WITH 0 MINVALUE 0;
CREATE SEQUENCE seq_atendimentos        START WITH 0 MINVALUE 0;
CREATE SEQUENCE seq_atendimento_exames  START WITH 0 MINVALUE 0;
CREATE SEQUENCE seq_laudos              START WITH 0 MINVALUE 0;
CREATE SEQUENCE seq_laudo_estruturas    START WITH 0 MINVALUE 0;
CREATE SEQUENCE seq_imagens             START WITH 0 MINVALUE 0;
CREATE SEQUENCE seq_lotes               START WITH 0 MINVALUE 0;
CREATE SEQUENCE seq_guias               START WITH 0 MINVALUE 0;
CREATE SEQUENCE seq_recebimentos        START WITH 0 MINVALUE 0;
CREATE SEQUENCE seq_notas_fiscais       START WITH 0 MINVALUE 0;
CREATE SEQUENCE seq_despesas            START WITH 0 MINVALUE 0;
CREATE SEQUENCE seq_categorias_despesa  START WITH 0 MINVALUE 0;
CREATE SEQUENCE seq_mensagens           START WITH 0 MINVALUE 0;
CREATE SEQUENCE seq_links_paciente      START WITH 0 MINVALUE 0;
CREATE SEQUENCE seq_integracoes         START WITH 0 MINVALUE 0;
CREATE SEQUENCE seq_auditoria           START WITH 0 MINVALUE 0;

-- =====================================================================
-- USUÁRIOS, PERFIS E PERMISSÕES
-- =====================================================================
CREATE TABLE perfis (
    id              bigint PRIMARY KEY DEFAULT nextval('seq_perfis'),
    codigo          text GENERATED ALWAYS AS ('PRF-' || lpad(id::text, 6, '0')) STORED UNIQUE,
    nome            text    NOT NULL,
    descricao       text,
    fixo            boolean NOT NULL DEFAULT false,   -- Administrador não pode ser alterado
    ativo           boolean NOT NULL DEFAULT true,
    criado_em       timestamptz NOT NULL DEFAULT now(),
    criado_por      bigint,
    atualizado_em   timestamptz NOT NULL DEFAULT now(),
    atualizado_por  bigint,
    desativado_em   timestamptz,
    desativado_por  bigint,
    versao_linha    integer NOT NULL DEFAULT 1
);
CREATE UNIQUE INDEX ux_perfis_nome ON perfis (lower(nome));

CREATE TABLE permissoes (
    chave       text PRIMARY KEY,          -- ex.: 'agenda_marcar'
    grupo       text NOT NULL,             -- ex.: 'Agenda'
    descricao   text NOT NULL,
    ordem       integer NOT NULL DEFAULT 0
);

CREATE TABLE perfil_permissoes (
    perfil_id       bigint NOT NULL REFERENCES perfis (id) ON DELETE RESTRICT,
    permissao_chave text   NOT NULL REFERENCES permissoes (chave) ON DELETE RESTRICT,
    permitido       boolean NOT NULL DEFAULT true,
    atualizado_em   timestamptz NOT NULL DEFAULT now(),
    atualizado_por  bigint,
    PRIMARY KEY (perfil_id, permissao_chave)
);

CREATE TABLE usuarios (
    id                  bigint PRIMARY KEY DEFAULT nextval('seq_usuarios'),
    codigo              text GENERATED ALWAYS AS ('USR-' || lpad(id::text, 6, '0')) STORED UNIQUE,
    nome                text    NOT NULL,
    login               text    NOT NULL,
    senha_hash          text,                          -- PBKDF2/Argon2 gerado pelo app; nunca texto puro
    perfil_id           bigint  NOT NULL REFERENCES perfis (id) ON DELETE RESTRICT,
    trocar_senha        boolean NOT NULL DEFAULT true, -- obriga a trocar no 1º acesso
    tentativas_falhas   integer NOT NULL DEFAULT 0,
    bloqueado_ate       timestamptz,                   -- bloqueio após 5 tentativas
    ultimo_acesso_em    timestamptz,
    ativo               boolean NOT NULL DEFAULT true,
    criado_em           timestamptz NOT NULL DEFAULT now(),
    criado_por          bigint,
    atualizado_em       timestamptz NOT NULL DEFAULT now(),
    atualizado_por      bigint,
    desativado_em       timestamptz,
    desativado_por      bigint,
    versao_linha        integer NOT NULL DEFAULT 1
);
CREATE UNIQUE INDEX ux_usuarios_login ON usuarios (lower(login));

CREATE TABLE estacoes (
    id                  bigint PRIMARY KEY DEFAULT nextval('seq_estacoes'),
    codigo              text GENERATED ALWAYS AS ('EST-' || lpad(id::text, 6, '0')) STORED UNIQUE,
    nome_pc             text NOT NULL,                 -- ex.: RECEPCAO-01 (nunca o IP)
    versao_app          text,
    ultimo_acesso_em    timestamptz,
    ativo               boolean NOT NULL DEFAULT true,
    criado_em           timestamptz NOT NULL DEFAULT now(),
    criado_por          bigint,
    atualizado_em       timestamptz NOT NULL DEFAULT now(),
    atualizado_por      bigint,
    desativado_em       timestamptz,
    desativado_por      bigint,
    versao_linha        integer NOT NULL DEFAULT 1
);
CREATE UNIQUE INDEX ux_estacoes_nome ON estacoes (upper(nome_pc));

CREATE TABLE sessoes (
    id              bigint PRIMARY KEY DEFAULT nextval('seq_sessoes'),
    usuario_id      bigint NOT NULL REFERENCES usuarios (id) ON DELETE RESTRICT,
    estacao_id      bigint NOT NULL REFERENCES estacoes (id) ON DELETE RESTRICT,
    iniciada_em     timestamptz NOT NULL DEFAULT now(),
    encerrada_em    timestamptz,                       -- preenchido ao fechar no X do Windows
    pid_banco       integer DEFAULT pg_backend_pid()
);
CREATE INDEX ix_sessoes_abertas ON sessoes (usuario_id) WHERE encerrada_em IS NULL;

CREATE TABLE tentativas_login (
    id          bigint PRIMARY KEY DEFAULT nextval('seq_tentativas_login'),
    login       text NOT NULL,
    estacao     text,
    sucesso     boolean NOT NULL,
    motivo      text,                                  -- 'senha_incorreta', 'bloqueado', 'inativo'...
    em          timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX ix_tentativas_login ON tentativas_login (lower(login), em DESC);

-- =====================================================================
-- CONFIGURAÇÕES DA CLÍNICA
-- =====================================================================
CREATE TABLE clinica (
    id              smallint PRIMARY KEY DEFAULT 0 CHECK (id = 0),   -- linha única
    nome            text NOT NULL DEFAULT 'Nome da Clínica',
    slogan          text,
    cnpj            text,
    inscricao_municipal text,
    logradouro      text, numero text, complemento text, bairro text,
    cidade          text, uf char(2), cep text, codigo_ibge text,
    telefone        text, whatsapp text, email text,
    profissional_nome     text,
    profissional_registro text,                      -- ex.: CRM-RN 0000
    cor_menu        text NOT NULL DEFAULT '#1F5F5B',
    cor_laudo       text,
    logo            bytea,
    logo_tipo       text,                            -- image/png, image/jpeg
    atualizado_em   timestamptz NOT NULL DEFAULT now(),
    atualizado_por  bigint,
    versao_linha    integer NOT NULL DEFAULT 1
);

-- Chave/valor para ajustes gerais (imagens, impressão, segurança...)
CREATE TABLE configuracoes (
    chave           text PRIMARY KEY,
    valor           text,
    descricao       text,
    atualizado_em   timestamptz NOT NULL DEFAULT now(),
    atualizado_por  bigint
);

CREATE TABLE horarios_trabalho (
    id              bigint PRIMARY KEY DEFAULT nextval('seq_horarios_trabalho'),
    dia_semana      smallint NOT NULL CHECK (dia_semana BETWEEN 0 AND 6),  -- 0 = domingo
    inicio          time NOT NULL,
    fim             time NOT NULL CHECK (fim > inicio),
    intervalo_min   smallint NOT NULL DEFAULT 20,
    ativo           boolean NOT NULL DEFAULT true,
    criado_em       timestamptz NOT NULL DEFAULT now(),
    criado_por      bigint,
    atualizado_em   timestamptz NOT NULL DEFAULT now(),
    atualizado_por  bigint,
    desativado_em   timestamptz,
    desativado_por  bigint,
    versao_linha    integer NOT NULL DEFAULT 1
);

CREATE TABLE excecoes_agenda (
    id              bigint PRIMARY KEY DEFAULT nextval('seq_excecoes_agenda'),
    data            date NOT NULL,
    tipo            text NOT NULL CHECK (tipo IN ('fechado', 'horario_extra')),
    inicio          time,
    fim             time,
    motivo          text,
    ativo           boolean NOT NULL DEFAULT true,
    criado_em       timestamptz NOT NULL DEFAULT now(),
    criado_por      bigint,
    atualizado_em   timestamptz NOT NULL DEFAULT now(),
    atualizado_por  bigint,
    desativado_em   timestamptz,
    desativado_por  bigint,
    versao_linha    integer NOT NULL DEFAULT 1,
    CHECK (tipo = 'fechado' OR (inicio IS NOT NULL AND fim IS NOT NULL AND fim > inicio))
);
CREATE INDEX ix_excecoes_data ON excecoes_agenda (data) WHERE ativo;

-- =====================================================================
-- CADASTROS
-- =====================================================================
CREATE TABLE pacientes (
    id              bigint PRIMARY KEY DEFAULT nextval('seq_pacientes'),
    codigo          text GENERATED ALWAYS AS ('PAC-' || lpad(id::text, 6, '0')) STORED UNIQUE,
    nome            text NOT NULL,
    data_nascimento date,
    cpf             text,
    telefone        text,
    whatsapp        boolean NOT NULL DEFAULT true,     -- telefone recebe WhatsApp?
    email           text,
    cep             text, logradouro text, numero text, complemento text,
    bairro          text, cidade text, uf char(2),
    observacoes     text,
    ativo           boolean NOT NULL DEFAULT true,
    criado_em       timestamptz NOT NULL DEFAULT now(),
    criado_por      bigint,
    atualizado_em   timestamptz NOT NULL DEFAULT now(),
    atualizado_por  bigint,
    desativado_em   timestamptz,
    desativado_por  bigint,
    versao_linha    integer NOT NULL DEFAULT 1
);
CREATE EXTENSION IF NOT EXISTS unaccent WITH SCHEMA public;
CREATE EXTENSION IF NOT EXISTS pg_trgm WITH SCHEMA public;
-- unaccent não é IMMUTABLE; wrapper para poder indexar a busca por nome sem acento
CREATE FUNCTION econ.sem_acento(text) RETURNS text
    LANGUAGE sql IMMUTABLE PARALLEL SAFE STRICT
    AS $$ SELECT lower(public.unaccent('public.unaccent'::regdictionary, $1)) $$;
CREATE INDEX ix_pacientes_nome_busca ON pacientes USING gin (econ.sem_acento(nome) public.gin_trgm_ops);
CREATE INDEX ix_pacientes_telefone ON pacientes (telefone);
CREATE UNIQUE INDEX ux_pacientes_cpf ON pacientes (cpf) WHERE cpf IS NOT NULL AND ativo;

CREATE TABLE medicos (
    id              bigint PRIMARY KEY DEFAULT nextval('seq_medicos'),
    codigo          text GENERATED ALWAYS AS ('MED-' || lpad(id::text, 6, '0')) STORED UNIQUE,
    nome            text NOT NULL,                     -- médico que encaminha
    contato         text,
    clinica         text,
    ativo           boolean NOT NULL DEFAULT true,
    criado_em       timestamptz NOT NULL DEFAULT now(),
    criado_por      bigint,
    atualizado_em   timestamptz NOT NULL DEFAULT now(),
    atualizado_por  bigint,
    desativado_em   timestamptz,
    desativado_por  bigint,
    versao_linha    integer NOT NULL DEFAULT 1
);
CREATE INDEX ix_medicos_nome ON medicos USING gin (econ.sem_acento(nome) public.gin_trgm_ops);

CREATE TABLE convenios (
    id                  bigint PRIMARY KEY DEFAULT nextval('seq_convenios'),
    codigo              text GENERATED ALWAYS AS ('CV-' || lpad(id::text, 6, '0')) STORED UNIQUE,
    nome                text NOT NULL,
    registro_ans        text,
    codigo_prestador    text,                          -- código da clínica na operadora
    versao_tiss         text DEFAULT '4.01.00',
    exige_senha         boolean NOT NULL DEFAULT false,
    prazo_pagamento_dias integer,
    contato             text,
    observacoes         text,
    ativo               boolean NOT NULL DEFAULT true,
    criado_em           timestamptz NOT NULL DEFAULT now(),
    criado_por          bigint,
    atualizado_em       timestamptz NOT NULL DEFAULT now(),
    atualizado_por      bigint,
    desativado_em       timestamptz,
    desativado_por      bigint,
    versao_linha        integer NOT NULL DEFAULT 1
);
CREATE UNIQUE INDEX ux_convenios_nome ON convenios (lower(nome)) WHERE ativo;

CREATE TABLE exames (
    id                  bigint PRIMARY KEY DEFAULT nextval('seq_exames'),
    codigo              text GENERATED ALWAYS AS ('EX-' || lpad(id::text, 6, '0')) STORED UNIQUE,
    nome                text NOT NULL,
    codigo_tuss         text,                          -- pode ficar vazio (a confirmar)
    preco_particular    numeric(12,2) NOT NULL DEFAULT 0 CHECK (preco_particular >= 0),
    custo_estimado      numeric(12,2) NOT NULL DEFAULT 0 CHECK (custo_estimado >= 0),
    duracao_estimada_min smallint NOT NULL DEFAULT 20, -- só estimativa: não bloqueia a agenda
    preparo             text,                          -- enviado no WhatsApp de confirmação
    avulso              boolean NOT NULL DEFAULT false,-- criado no balcão pelo "+ Outro exame"
    ativo               boolean NOT NULL DEFAULT true,
    criado_em           timestamptz NOT NULL DEFAULT now(),
    criado_por          bigint,
    atualizado_em       timestamptz NOT NULL DEFAULT now(),
    atualizado_por      bigint,
    desativado_em       timestamptz,
    desativado_por      bigint,
    versao_linha        integer NOT NULL DEFAULT 1
);
CREATE INDEX ix_exames_nome ON exames USING gin (econ.sem_acento(nome) public.gin_trgm_ops);

-- Estruturas avaliadas no laudo, com o texto "Normal" padrão salvo
CREATE TABLE exame_estruturas (
    id              bigint PRIMARY KEY DEFAULT nextval('seq_exame_estruturas'),
    exame_id        bigint NOT NULL REFERENCES exames (id) ON DELETE RESTRICT,
    nome            text NOT NULL,                     -- ex.: Fígado
    texto_normal    text NOT NULL DEFAULT '',          -- frase padrão quando "Normal"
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
CREATE INDEX ix_exame_estruturas_exame ON exame_estruturas (exame_id, ordem);

CREATE TABLE convenio_precos (
    id              bigint PRIMARY KEY DEFAULT nextval('seq_convenio_precos'),
    convenio_id     bigint NOT NULL REFERENCES convenios (id) ON DELETE RESTRICT,
    exame_id        bigint NOT NULL REFERENCES exames (id) ON DELETE RESTRICT,
    codigo_tuss     text,
    valor           numeric(12,2) NOT NULL CHECK (valor >= 0),
    ativo           boolean NOT NULL DEFAULT true,
    criado_em       timestamptz NOT NULL DEFAULT now(),
    criado_por      bigint,
    atualizado_em   timestamptz NOT NULL DEFAULT now(),
    atualizado_por  bigint,
    desativado_em   timestamptz,
    desativado_por  bigint,
    versao_linha    integer NOT NULL DEFAULT 1
);
CREATE UNIQUE INDEX ux_convenio_precos ON convenio_precos (convenio_id, exame_id) WHERE ativo;

-- =====================================================================
-- AGENDA E ATENDIMENTOS
-- =====================================================================
CREATE TABLE atendimentos (
    id                      bigint PRIMARY KEY DEFAULT nextval('seq_atendimentos'),
    codigo                  text GENERATED ALWAYS AS ('AT-' || lpad(id::text, 6, '0')) STORED UNIQUE,
    paciente_id             bigint NOT NULL REFERENCES pacientes (id) ON DELETE RESTRICT,
    data_hora               timestamptz NOT NULL,      -- encaixes no mesmo horário são permitidos
    urgencia                boolean NOT NULL DEFAULT false,
    status                  text NOT NULL DEFAULT 'agendado'
                            CHECK (status IN ('agendado','confirmado','presente','em_exame',
                                              'aguardando_laudo','concluido','faltou','cancelado')),
    medico_solicitante_id   bigint REFERENCES medicos (id) ON DELETE RESTRICT,
    forma_pagamento         text NOT NULL DEFAULT 'particular'
                            CHECK (forma_pagamento IN ('particular','convenio','cortesia')),
    convenio_id             bigint REFERENCES convenios (id) ON DELETE RESTRICT,
    carteirinha             text,
    senha_autorizacao       text,
    ordem_fila_laudo        integer,                   -- reordenação ‹ › na tela Laudar hoje
    observacoes             text,
    cancelado_em            timestamptz,
    cancelado_por           bigint,
    motivo_cancelamento     text,
    ativo                   boolean NOT NULL DEFAULT true,
    criado_em               timestamptz NOT NULL DEFAULT now(),
    criado_por              bigint,
    atualizado_em           timestamptz NOT NULL DEFAULT now(),
    atualizado_por          bigint,
    desativado_em           timestamptz,
    desativado_por          bigint,
    versao_linha            integer NOT NULL DEFAULT 1,
    CHECK (forma_pagamento <> 'convenio' OR convenio_id IS NOT NULL)
);
CREATE INDEX ix_atendimentos_data ON atendimentos (data_hora) WHERE ativo;
CREATE INDEX ix_atendimentos_paciente ON atendimentos (paciente_id, data_hora DESC);
CREATE INDEX ix_atendimentos_status ON atendimentos (status) WHERE ativo;

-- Cada exame do atendimento: AT-000451-1, AT-000451-2...
CREATE TABLE atendimento_exames (
    id                  bigint PRIMARY KEY DEFAULT nextval('seq_atendimento_exames'),
    atendimento_id      bigint   NOT NULL REFERENCES atendimentos (id) ON DELETE RESTRICT,
    numero              smallint NOT NULL CHECK (numero >= 1),
    codigo              text GENERATED ALWAYS AS
                        ('AT-' || lpad(atendimento_id::text, 6, '0') || '-' || numero::text) STORED UNIQUE,
    exame_id            bigint REFERENCES exames (id) ON DELETE RESTRICT,
    exame_avulso_nome   text,                          -- exame digitado no balcão
    valor               numeric(12,2) NOT NULL DEFAULT 0 CHECK (valor >= 0),
    ordem_laudo         smallint,
    ativo               boolean NOT NULL DEFAULT true,
    criado_em           timestamptz NOT NULL DEFAULT now(),
    criado_por          bigint,
    atualizado_em       timestamptz NOT NULL DEFAULT now(),
    atualizado_por      bigint,
    desativado_em       timestamptz,
    desativado_por      bigint,
    versao_linha        integer NOT NULL DEFAULT 1,
    UNIQUE (atendimento_id, numero),
    CHECK (exame_id IS NOT NULL OR exame_avulso_nome IS NOT NULL)
);
CREATE INDEX ix_atendimento_exames_exame ON atendimento_exames (exame_id);

-- =====================================================================
-- LAUDOS E IMAGENS
-- =====================================================================
CREATE TABLE laudos (
    id                  bigint PRIMARY KEY DEFAULT nextval('seq_laudos'),
    codigo              text GENERATED ALWAYS AS ('LD-' || lpad(id::text, 6, '0')) STORED UNIQUE,
    atendimento_exame_id bigint NOT NULL REFERENCES atendimento_exames (id) ON DELETE RESTRICT,
    status              text NOT NULL DEFAULT 'rascunho'
                        CHECK (status IN ('rascunho','pronto','com_medica','assinado','entregue')),
    impressao_diagnostica text,                        -- conclusão
    observacoes         text,
    qtd_imagens_impressao smallint NOT NULL DEFAULT 4 CHECK (qtd_imagens_impressao BETWEEN 0 AND 8),
    em_edicao_por       bigint,                        -- trava "em edição" entre computadores
    em_edicao_estacao   text,
    em_edicao_desde     timestamptz,
    pronto_em           timestamptz,
    pronto_por          bigint,
    assinado_em         timestamptz,
    assinado_por        bigint,
    tipo_assinatura     text CHECK (tipo_assinatura IN ('icp_brasil','gov_br','manual')),
    hash_documento      text,                          -- SHA-256 do PDF assinado
    pdf_caminho         text,                          -- relativo a \\SERVIDOR\Econcenter
    ativo               boolean NOT NULL DEFAULT true,
    criado_em           timestamptz NOT NULL DEFAULT now(),
    criado_por          bigint,
    atualizado_em       timestamptz NOT NULL DEFAULT now(),
    atualizado_por      bigint,
    desativado_em       timestamptz,
    desativado_por      bigint,
    versao_linha        integer NOT NULL DEFAULT 1
);
-- Um laudo ativo por exame do atendimento (reabrir = mesmo laudo)
CREATE UNIQUE INDEX ux_laudos_exame ON laudos (atendimento_exame_id) WHERE ativo;
CREATE INDEX ix_laudos_status ON laudos (status) WHERE ativo;

CREATE TABLE laudo_estruturas (
    id                  bigint PRIMARY KEY DEFAULT nextval('seq_laudo_estruturas'),
    laudo_id            bigint NOT NULL REFERENCES laudos (id) ON DELETE RESTRICT,
    exame_estrutura_id  bigint REFERENCES exame_estruturas (id) ON DELETE RESTRICT,
    nome                text NOT NULL,                 -- cópia do nome (o cadastro pode mudar depois)
    situacao            text NOT NULL DEFAULT 'normal' CHECK (situacao IN ('normal','alterado')),
    texto               text NOT NULL DEFAULT '',      -- texto normal ou o digitado se alterado
    ordem               smallint NOT NULL DEFAULT 0,
    atualizado_em       timestamptz NOT NULL DEFAULT now(),
    atualizado_por      bigint,
    versao_linha        integer NOT NULL DEFAULT 1,
    UNIQUE (laudo_id, ordem)
);

CREATE TABLE imagens (
    id                  bigint PRIMARY KEY DEFAULT nextval('seq_imagens'),
    codigo              text GENERATED ALWAYS AS ('IMG-' || lpad(id::text, 6, '0')) STORED UNIQUE,
    atendimento_exame_id bigint NOT NULL REFERENCES atendimento_exames (id) ON DELETE RESTRICT,
    tipo                text NOT NULL DEFAULT 'imagem' CHECK (tipo IN ('imagem','video')),
    origem              text NOT NULL DEFAULT 'pasta' CHECK (origem IN ('dicom','pasta','manual')),
    caminho_arquivo     text NOT NULL,                 -- relativo a \\SERVIDOR\Econcenter
    miniatura_caminho   text,
    sop_instance_uid    text,                          -- DICOM
    sha256              text,
    ordem               smallint NOT NULL DEFAULT 0,
    incluir_no_laudo    boolean NOT NULL DEFAULT true,
    enviado_drive_em    timestamptz,
    ativo               boolean NOT NULL DEFAULT true,
    criado_em           timestamptz NOT NULL DEFAULT now(),
    criado_por          bigint,
    atualizado_em       timestamptz NOT NULL DEFAULT now(),
    atualizado_por      bigint,
    desativado_em       timestamptz,
    desativado_por      bigint,
    versao_linha        integer NOT NULL DEFAULT 1
);
CREATE INDEX ix_imagens_exame ON imagens (atendimento_exame_id, ordem);
CREATE UNIQUE INDEX ux_imagens_sop ON imagens (sop_instance_uid) WHERE sop_instance_uid IS NOT NULL;

-- =====================================================================
-- CONVÊNIOS: LOTES E GUIAS (TISS)
-- =====================================================================
CREATE TABLE lotes (
    id              bigint PRIMARY KEY DEFAULT nextval('seq_lotes'),
    codigo          text GENERATED ALWAYS AS ('LT-' || lpad(id::text, 6, '0')) STORED UNIQUE,
    convenio_id     bigint NOT NULL REFERENCES convenios (id) ON DELETE RESTRICT,
    competencia     date NOT NULL,                     -- 1º dia do mês
    status          text NOT NULL DEFAULT 'aberto'
                    CHECK (status IN ('aberto','fechado','enviado','pago','pago_parcial')),
    enviado_em      timestamptz,
    protocolo       text,
    xml_caminho     text,
    valor_total     numeric(12,2) NOT NULL DEFAULT 0,
    valor_pago      numeric(12,2) NOT NULL DEFAULT 0,
    ativo           boolean NOT NULL DEFAULT true,
    criado_em       timestamptz NOT NULL DEFAULT now(),
    criado_por      bigint,
    atualizado_em   timestamptz NOT NULL DEFAULT now(),
    atualizado_por  bigint,
    desativado_em   timestamptz,
    desativado_por  bigint,
    versao_linha    integer NOT NULL DEFAULT 1
);

CREATE TABLE guias (
    id                  bigint PRIMARY KEY DEFAULT nextval('seq_guias'),
    codigo              text GENERATED ALWAYS AS ('GP-' || lpad(id::text, 6, '0')) STORED UNIQUE,
    atendimento_id      bigint NOT NULL REFERENCES atendimentos (id) ON DELETE RESTRICT,
    convenio_id         bigint NOT NULL REFERENCES convenios (id) ON DELETE RESTRICT,
    lote_id             bigint REFERENCES lotes (id) ON DELETE RESTRICT,
    tipo_guia           text NOT NULL DEFAULT 'sp_sadt',
    numero_guia_prestador text,
    numero_guia_operadora text,
    senha               text,
    carteirinha         text,
    status              text NOT NULL DEFAULT 'pendente'
                        CHECK (status IN ('pendente','autorizada','em_lote','enviada','paga','glosada','glosa_parcial','recurso')),
    valor               numeric(12,2) NOT NULL DEFAULT 0,
    valor_glosado       numeric(12,2) NOT NULL DEFAULT 0,
    motivo_glosa        text,
    ativo               boolean NOT NULL DEFAULT true,
    criado_em           timestamptz NOT NULL DEFAULT now(),
    criado_por          bigint,
    atualizado_em       timestamptz NOT NULL DEFAULT now(),
    atualizado_por      bigint,
    desativado_em       timestamptz,
    desativado_por      bigint,
    versao_linha        integer NOT NULL DEFAULT 1
);
CREATE INDEX ix_guias_status ON guias (convenio_id, status) WHERE ativo;

-- =====================================================================
-- FINANCEIRO E NOTA FISCAL
-- =====================================================================
CREATE TABLE recebimentos (
    id              bigint PRIMARY KEY DEFAULT nextval('seq_recebimentos'),
    codigo          text GENERATED ALWAYS AS ('REC-' || lpad(id::text, 6, '0')) STORED UNIQUE,
    atendimento_id  bigint REFERENCES atendimentos (id) ON DELETE RESTRICT,
    lote_id         bigint REFERENCES lotes (id) ON DELETE RESTRICT,
    forma           text NOT NULL CHECK (forma IN ('dinheiro','pix','debito','credito','convenio','outro')),
    valor           numeric(12,2) NOT NULL CHECK (valor > 0),
    recebido_em     date NOT NULL DEFAULT current_date,
    observacoes     text,
    ativo           boolean NOT NULL DEFAULT true,
    criado_em       timestamptz NOT NULL DEFAULT now(),
    criado_por      bigint,
    atualizado_em   timestamptz NOT NULL DEFAULT now(),
    atualizado_por  bigint,
    desativado_em   timestamptz,
    desativado_por  bigint,
    versao_linha    integer NOT NULL DEFAULT 1,
    CHECK (atendimento_id IS NOT NULL OR lote_id IS NOT NULL)
);
CREATE INDEX ix_recebimentos_data ON recebimentos (recebido_em) WHERE ativo;

CREATE TABLE notas_fiscais (
    id                  bigint PRIMARY KEY DEFAULT nextval('seq_notas_fiscais'),
    codigo              text GENERATED ALWAYS AS ('NF-' || lpad(id::text, 6, '0')) STORED UNIQUE,
    atendimento_id      bigint REFERENCES atendimentos (id) ON DELETE RESTRICT,
    recebimento_id      bigint REFERENCES recebimentos (id) ON DELETE RESTRICT,
    tomador_nome        text NOT NULL,
    tomador_documento   text,
    valor_servicos      numeric(12,2) NOT NULL CHECK (valor_servicos > 0),
    codigo_servico      text NOT NULL DEFAULT '40205',   -- LC 116 item 4.02 (padrão nacional)
    discriminacao       text,
    provedor            text,                            -- focus_nfe, nfe_io, plugnotas
    referencia_provedor text UNIQUE,
    status              text NOT NULL DEFAULT 'pendente'
                        CHECK (status IN ('pendente','processando','autorizada','rejeitada','cancelada')),
    numero              text,
    chave_acesso        text,
    mensagem_retorno    text,
    xml_caminho         text,
    pdf_caminho         text,
    emitida_em          timestamptz,
    ativo               boolean NOT NULL DEFAULT true,
    criado_em           timestamptz NOT NULL DEFAULT now(),
    criado_por          bigint,
    atualizado_em       timestamptz NOT NULL DEFAULT now(),
    atualizado_por      bigint,
    desativado_em       timestamptz,
    desativado_por      bigint,
    versao_linha        integer NOT NULL DEFAULT 1
);

CREATE TABLE categorias_despesa (
    id              bigint PRIMARY KEY DEFAULT nextval('seq_categorias_despesa'),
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
CREATE UNIQUE INDEX ux_categorias_despesa ON categorias_despesa (lower(nome)) WHERE ativo;

CREATE TABLE despesas (
    id              bigint PRIMARY KEY DEFAULT nextval('seq_despesas'),
    codigo          text GENERATED ALWAYS AS ('DSP-' || lpad(id::text, 6, '0')) STORED UNIQUE,
    descricao       text NOT NULL,
    categoria_id    bigint REFERENCES categorias_despesa (id) ON DELETE RESTRICT,
    valor           numeric(12,2) NOT NULL CHECK (valor > 0),
    data_competencia date NOT NULL DEFAULT current_date,
    vencimento      date,
    pago_em         date,
    recorrente      boolean NOT NULL DEFAULT false,
    observacoes     text,
    ativo           boolean NOT NULL DEFAULT true,
    criado_em       timestamptz NOT NULL DEFAULT now(),
    criado_por      bigint,
    atualizado_em   timestamptz NOT NULL DEFAULT now(),
    atualizado_por  bigint,
    desativado_em   timestamptz,
    desativado_por  bigint,
    versao_linha    integer NOT NULL DEFAULT 1
);
CREATE INDEX ix_despesas_competencia ON despesas (data_competencia) WHERE ativo;

-- =====================================================================
-- INTEGRAÇÕES: WHATSAPP, GOOGLE DRIVE, LINK DO PACIENTE
-- =====================================================================
CREATE TABLE integracoes (
    id              bigint PRIMARY KEY DEFAULT nextval('seq_integracoes'),
    tipo            text NOT NULL CHECK (tipo IN ('whatsapp','google_drive','nfse','assinatura','nuvem')),
    provedor        text NOT NULL,                     -- uazapi, zapi, meta_oficial, focus_nfe...
    configuracao    jsonb NOT NULL DEFAULT '{}',       -- dados não secretos (URL, instância...)
    segredo_cifrado bytea,                             -- token/chave cifrado pelo app (AES-GCM)
    habilitada      boolean NOT NULL DEFAULT false,
    ultimo_teste_em timestamptz,
    ultimo_teste_ok boolean,
    ativo           boolean NOT NULL DEFAULT true,
    criado_em       timestamptz NOT NULL DEFAULT now(),
    criado_por      bigint,
    atualizado_em   timestamptz NOT NULL DEFAULT now(),
    atualizado_por  bigint,
    desativado_em   timestamptz,
    desativado_por  bigint,
    versao_linha    integer NOT NULL DEFAULT 1
);
CREATE UNIQUE INDEX ux_integracoes_tipo ON integracoes (tipo) WHERE habilitada AND ativo;

CREATE TABLE mensagens (
    id              bigint PRIMARY KEY DEFAULT nextval('seq_mensagens'),
    atendimento_id  bigint REFERENCES atendimentos (id) ON DELETE RESTRICT,
    paciente_id     bigint REFERENCES pacientes (id) ON DELETE RESTRICT,
    canal           text NOT NULL DEFAULT 'whatsapp',
    tipo            text NOT NULL CHECK (tipo IN ('confirmacao','preparo','lembrete','resultado','outro')),
    destino         text NOT NULL,
    conteudo        text NOT NULL,
    status          text NOT NULL DEFAULT 'pendente'
                    CHECK (status IN ('pendente','enviada','entregue','lida','respondida','falhou')),
    resposta        text,
    id_externo      text,
    erro            text,
    enviada_em      timestamptz,
    criado_em       timestamptz NOT NULL DEFAULT now(),
    criado_por      bigint,
    atualizado_em   timestamptz NOT NULL DEFAULT now(),
    atualizado_por  bigint,
    versao_linha    integer NOT NULL DEFAULT 1
);
CREATE INDEX ix_mensagens_pendentes ON mensagens (status, criado_em) WHERE status = 'pendente';

CREATE TABLE links_paciente (
    id              bigint PRIMARY KEY DEFAULT nextval('seq_links_paciente'),
    atendimento_id  bigint NOT NULL REFERENCES atendimentos (id) ON DELETE RESTRICT,
    token_hash      text NOT NULL UNIQUE,              -- só o hash; o token vai no link
    expira_em       timestamptz NOT NULL,
    acessos         integer NOT NULL DEFAULT 0,
    ultimo_acesso_em timestamptz,
    ativo           boolean NOT NULL DEFAULT true,
    criado_em       timestamptz NOT NULL DEFAULT now(),
    criado_por      bigint,
    atualizado_em   timestamptz NOT NULL DEFAULT now(),
    atualizado_por  bigint,
    desativado_em   timestamptz,
    desativado_por  bigint,
    versao_linha    integer NOT NULL DEFAULT 1
);

-- =====================================================================
-- AUDITORIA (log de alterações — "quem mudou o quê")
-- =====================================================================
CREATE TABLE auditoria (
    id          bigint PRIMARY KEY DEFAULT nextval('seq_auditoria'),
    tabela      text NOT NULL,
    registro_id text NOT NULL,
    acao        text NOT NULL CHECK (acao IN ('INSERT','UPDATE','DESATIVAR','REATIVAR')),
    antes       jsonb,
    depois      jsonb,
    usuario_id  bigint,
    estacao     text,
    em          timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX ix_auditoria_registro ON auditoria (tabela, registro_id, em DESC);

-- =====================================================================
-- FUNÇÕES E TRIGGERS GENÉRICOS
-- =====================================================================

-- Usuário e estação da conexão atual (definidos pelo app)
CREATE FUNCTION econ.usuario_atual() RETURNS bigint LANGUAGE sql STABLE AS $$
    SELECT nullif(current_setting('econ.usuario_id', true), '')::bigint
$$;
CREATE FUNCTION econ.estacao_atual() RETURNS text LANGUAGE sql STABLE AS $$
    SELECT nullif(current_setting('econ.estacao', true), '')
$$;

-- Nunca apagar: bloqueia DELETE em qualquer tabela
CREATE FUNCTION econ.tg_bloquear_delete() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'Exclusão não permitida em %. Use desativar (ativo = false).', TG_TABLE_NAME
        USING ERRCODE = 'P0001', HINT = 'ECON-DEL-01';
END $$;

-- Preenche criado_por/atualizado_*, incrementa versao_linha, trata desativação
CREATE FUNCTION econ.tg_controle_linha() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    v_usuario bigint := econ.usuario_atual();
    v_novo    jsonb  := to_jsonb(NEW);
BEGIN
    IF TG_OP = 'INSERT' THEN
        IF v_novo ? 'criado_por' THEN
            IF NEW.criado_por IS NULL THEN NEW.criado_por := v_usuario; END IF;
        END IF;
        IF v_novo ? 'atualizado_por' THEN NEW.atualizado_por := v_usuario; END IF;
        RETURN NEW;
    END IF;

    -- UPDATE
    IF v_novo ? 'versao_linha' THEN
        NEW.versao_linha := OLD.versao_linha + 1;
    END IF;
    IF v_novo ? 'atualizado_em' THEN NEW.atualizado_em := now(); END IF;
    IF v_novo ? 'atualizado_por' THEN NEW.atualizado_por := v_usuario; END IF;
    IF v_novo ? 'criado_em' THEN
        NEW.criado_em := OLD.criado_em;                -- criação é imutável
    END IF;
    IF v_novo ? 'criado_por' THEN NEW.criado_por := OLD.criado_por; END IF;

    IF v_novo ? 'desativado_em' THEN
        IF OLD.ativo AND NOT NEW.ativo THEN
            NEW.desativado_em  := now();
            NEW.desativado_por := v_usuario;
        ELSIF NOT OLD.ativo AND NEW.ativo THEN
            NEW.desativado_em  := NULL;
            NEW.desativado_por := NULL;
        END IF;
    END IF;
    RETURN NEW;
END $$;

-- Grava auditoria
CREATE FUNCTION econ.tg_auditoria() RETURNS trigger LANGUAGE plpgsql AS $$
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
        -- guarda só as colunas que mudaram
        SELECT jsonb_object_agg(k, v_antes -> k), jsonb_object_agg(k, v_depois -> k)
          INTO v_antes, v_depois
          FROM jsonb_object_keys(v_depois) k
         WHERE (v_antes -> k) IS DISTINCT FROM (v_depois -> k)
           AND k NOT IN ('atualizado_em','versao_linha','atualizado_por','senha_hash','segredo_cifrado','logo');
        IF v_depois IS NULL THEN RETURN NEW; END IF;
    ELSE
        v_depois := v_depois - 'senha_hash' - 'segredo_cifrado' - 'logo';
    END IF;

    INSERT INTO econ.auditoria (tabela, registro_id, acao, antes, depois, usuario_id, estacao)
    VALUES (TG_TABLE_NAME,
            coalesce(to_jsonb(NEW) ->> 'id', to_jsonb(NEW) ->> 'chave',
                     (to_jsonb(NEW) ->> 'perfil_id') || ':' || (to_jsonb(NEW) ->> 'permissao_chave')),
            v_acao, v_antes, v_depois, econ.usuario_atual(), econ.estacao_atual());
    RETURN NEW;
END $$;

-- Avisa os outros computadores (LISTEN econ_mudancas)
CREATE FUNCTION econ.tg_notificar() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    PERFORM pg_notify('econ_mudancas', json_build_object(
        'tabela', TG_TABLE_NAME,
        'id',     to_jsonb(NEW) ->> 'id',
        'acao',   TG_OP,
        'estacao', econ.estacao_atual()
    )::text);
    RETURN NEW;
END $$;

-- Liga os triggers em todas as tabelas do schema
DO $$
DECLARE
    t record;
BEGIN
    FOR t IN
        SELECT c.relname
          FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
         WHERE n.nspname = 'econ' AND c.relkind = 'r'
    LOOP
        EXECUTE format('CREATE TRIGGER tg_00_bloquear_delete BEFORE DELETE ON econ.%I
                        FOR EACH ROW EXECUTE FUNCTION econ.tg_bloquear_delete()', t.relname);

        IF t.relname NOT IN ('versao_banco','auditoria','tentativas_login','sessoes','permissoes') THEN
            EXECUTE format('CREATE TRIGGER tg_10_controle_linha BEFORE INSERT OR UPDATE ON econ.%I
                            FOR EACH ROW EXECUTE FUNCTION econ.tg_controle_linha()', t.relname);
            EXECUTE format('CREATE TRIGGER tg_90_auditoria AFTER INSERT OR UPDATE ON econ.%I
                            FOR EACH ROW EXECUTE FUNCTION econ.tg_auditoria()', t.relname);
        END IF;
    END LOOP;
END $$;

-- Também bloqueia TRUNCATE (que não dispara trigger de linha)
CREATE FUNCTION econ.tg_bloquear_truncate() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'TRUNCATE não permitido em %.', TG_TABLE_NAME USING HINT = 'ECON-DEL-02';
END $$;
DO $$
DECLARE t record;
BEGIN
    FOR t IN SELECT tablename FROM pg_tables WHERE schemaname = 'econ' LOOP
        EXECUTE format('CREATE TRIGGER tg_00_bloquear_truncate BEFORE TRUNCATE ON econ.%I
                        FOR EACH STATEMENT EXECUTE FUNCTION econ.tg_bloquear_truncate()', t.tablename);
    END LOOP;
END $$;

-- Tempo real nas telas que vários computadores olham ao mesmo tempo
CREATE TRIGGER tg_95_notificar AFTER INSERT OR UPDATE ON atendimentos       FOR EACH ROW EXECUTE FUNCTION econ.tg_notificar();
CREATE TRIGGER tg_95_notificar AFTER INSERT OR UPDATE ON atendimento_exames FOR EACH ROW EXECUTE FUNCTION econ.tg_notificar();
CREATE TRIGGER tg_95_notificar AFTER INSERT OR UPDATE ON laudos             FOR EACH ROW EXECUTE FUNCTION econ.tg_notificar();
CREATE TRIGGER tg_95_notificar AFTER INSERT OR UPDATE ON pacientes          FOR EACH ROW EXECUTE FUNCTION econ.tg_notificar();
CREATE TRIGGER tg_95_notificar AFTER INSERT OR UPDATE ON imagens            FOR EACH ROW EXECUTE FUNCTION econ.tg_notificar();
CREATE TRIGGER tg_95_notificar AFTER INSERT OR UPDATE ON mensagens          FOR EACH ROW EXECUTE FUNCTION econ.tg_notificar();

-- Chaves estrangeiras de "quem fez" → usuarios
DO $$
DECLARE c record;
BEGIN
    FOR c IN
        SELECT table_name, column_name
          FROM information_schema.columns
         WHERE table_schema = 'econ'
           AND column_name IN ('criado_por','atualizado_por','desativado_por','cancelado_por',
                               'pronto_por','assinado_por','em_edicao_por')
           AND table_name <> 'auditoria'
    LOOP
        EXECUTE format('ALTER TABLE econ.%I ADD CONSTRAINT fk_%s_%s FOREIGN KEY (%I)
                        REFERENCES econ.usuarios (id) ON DELETE RESTRICT',
                       c.table_name, c.table_name, c.column_name, c.column_name);
    END LOOP;
END $$;

-- =====================================================================
-- VIEWS ÚTEIS
-- =====================================================================

-- Histórico do paciente (tela Pacientes / Comparar com exames anteriores)
CREATE VIEW vw_historico_paciente AS
SELECT p.id  AS paciente_id, p.codigo AS paciente_codigo, p.nome AS paciente_nome,
       a.id  AS atendimento_id, a.codigo AS atendimento_codigo, a.data_hora, a.status,
       ae.id AS atendimento_exame_id, ae.codigo AS exame_atendimento_codigo,
       coalesce(e.nome, ae.exame_avulso_nome) AS exame_nome,
       l.id  AS laudo_id, l.codigo AS laudo_codigo, l.status AS laudo_status,
       l.impressao_diagnostica,
       (SELECT count(*) FROM imagens i WHERE i.atendimento_exame_id = ae.id AND i.ativo) AS qtd_imagens
  FROM pacientes p
  JOIN atendimentos a        ON a.paciente_id = p.id AND a.ativo
  JOIN atendimento_exames ae ON ae.atendimento_id = a.id AND ae.ativo
  LEFT JOIN exames e         ON e.id = ae.exame_id
  LEFT JOIN laudos l         ON l.atendimento_exame_id = ae.id AND l.ativo;

-- Lucro por exame (aba Financeiro → Lucro por exame)
CREATE VIEW vw_lucro_por_exame AS
SELECT date_trunc('month', a.data_hora)::date AS mes,
       coalesce(e.nome, ae.exame_avulso_nome) AS exame,
       count(*)                               AS quantidade,
       sum(ae.valor)                          AS receita,
       sum(coalesce(e.custo_estimado, 0))     AS custo,
       sum(ae.valor) - sum(coalesce(e.custo_estimado, 0)) AS lucro
  FROM atendimento_exames ae
  JOIN atendimentos a ON a.id = ae.atendimento_id
  LEFT JOIN exames e  ON e.id = ae.exame_id
 WHERE ae.ativo AND a.ativo AND a.status NOT IN ('cancelado','faltou')
 GROUP BY 1, 2;

INSERT INTO versao_banco (versao, descricao) VALUES (1, 'Estrutura inicial');
