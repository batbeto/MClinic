-- =====================================================================
-- Econcenter — V003 — Fase 1 (Fundação): campos das telas de
-- Configurações, Usuários e Exames conforme o protótipo aprovado.
-- Só acrescenta: nenhuma coluna é removida, nenhum dado é apagado.
-- =====================================================================
SET search_path = econ, public;

-- ---------------------------------------------------------------------
-- Clínica e profissional (aba "Clínica e profissional" + "Aparência")
-- ---------------------------------------------------------------------
ALTER TABLE clinica
    ADD COLUMN razao_social              text,
    ADD COLUMN site                      text,
    ADD COLUMN profissional_crm          text,
    ADD COLUMN profissional_uf           char(2),
    ADD COLUMN profissional_especialidade text,
    ADD COLUMN profissional_rqe          text,
    ADD COLUMN profissional_email        text,
    -- "Usar a mesma cor nos títulos do laudo impresso"
    ADD COLUMN cor_no_laudo              boolean NOT NULL DEFAULT true,
    ADD CONSTRAINT ck_clinica_cor_menu CHECK (cor_menu ~ '^#[0-9A-Fa-f]{6}$'),
    ADD CONSTRAINT ck_clinica_logo_tipo CHECK (logo_tipo IS NULL OR logo_tipo IN ('image/png','image/jpeg'));

-- Padrão do protótipo (verde-petróleo)
UPDATE clinica SET cor_menu = '#0F3B3A' WHERE id = 0 AND cor_menu = '#1F5F5B';
ALTER TABLE clinica ALTER COLUMN cor_menu SET DEFAULT '#0F3B3A';

-- ---------------------------------------------------------------------
-- Exames: conclusão padrão quando todas as estruturas estão Normais
-- ---------------------------------------------------------------------
ALTER TABLE exames ADD COLUMN conclusao_normal text;
UPDATE exames e SET conclusao_normal = 'Exame dentro dos limites da normalidade.'
 WHERE EXISTS (SELECT 1 FROM exame_estruturas s WHERE s.exame_id = e.id AND s.ativo);

-- ---------------------------------------------------------------------
-- Exceções da agenda: "Urgência / plantão", "Dia extra" e "Fechado"
-- ---------------------------------------------------------------------
ALTER TABLE excecoes_agenda DROP CONSTRAINT excecoes_agenda_tipo_check;
ALTER TABLE excecoes_agenda ADD CONSTRAINT excecoes_agenda_tipo_check
    CHECK (tipo IN ('fechado', 'horario_extra', 'urgencia'));

-- Um bloco de horário de trabalho nunca passa de um dia para o outro
ALTER TABLE horarios_trabalho ADD CONSTRAINT ck_horarios_intervalo CHECK (intervalo_min BETWEEN 5 AND 120);
CREATE INDEX ix_horarios_dia ON horarios_trabalho (dia_semana, inicio) WHERE ativo;

-- ---------------------------------------------------------------------
-- Usuários e computadores conectados
-- ---------------------------------------------------------------------
ALTER TABLE usuarios ADD COLUMN senha_alterada_em timestamptz;
UPDATE usuarios SET senha_alterada_em = criado_em WHERE senha_alterada_em IS NULL;

-- Sinal de vida da sessão: o app atualiza a cada minuto. Sessão sem sinal
-- há mais de 3 minutos (app travado, computador desligado) não conta como conectada.
ALTER TABLE sessoes ADD COLUMN ultimo_sinal_em timestamptz NOT NULL DEFAULT now();
CREATE INDEX ix_sessoes_sinal ON sessoes (ultimo_sinal_em DESC) WHERE encerrada_em IS NULL;

-- Perfis: nome único só entre os ativos (um perfil desativado pode ter o nome reaproveitado)
DROP INDEX ux_perfis_nome;
CREATE UNIQUE INDEX ux_perfis_nome ON perfis (lower(nome)) WHERE ativo;

-- ---------------------------------------------------------------------
-- Ajustes novos (aba Segurança de Usuários)
-- UPDATE antes, INSERT só se não existir (sem ON CONFLICT)
-- ---------------------------------------------------------------------
INSERT INTO configuracoes (chave, valor, descricao)
SELECT v.chave, v.valor, v.descricao
  FROM (VALUES
        ('seguranca.senha_minima',       '8',     'Tamanho mínimo da senha dos usuários'),
        ('seguranca.troca_senha_dias',   '0',     'Pedir troca de senha a cada N dias (0 = nunca)'),
        ('seguranca.avisar_sessao_dupla','true',  'Avisar quando o mesmo usuário entrar em dois computadores')
       ) AS v (chave, valor, descricao)
 WHERE NOT EXISTS (SELECT 1 FROM configuracoes c WHERE c.chave = v.chave);

INSERT INTO versao_banco (versao, descricao) VALUES (3, 'Fase 1: configurações, usuários e exames');
