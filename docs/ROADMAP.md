# Roteiro de construção — Econcenter

Estimativa: MVP (fases 1 a 3) em 3–4 semanas de trabalho conjunto; produção completa em 2–3 meses.
Cada fase termina com: compila sem erro, testes passando, teste manual na tela comparando com o protótipo.

## ✅ Fase 0 — Kit inicial (pronto)
- [x] Estrutura da solução .NET 10 (Core, Dados, Desktop, Implantador, Nuvem, Testes)
- [x] Banco: 33 tabelas, códigos a partir de 0, sem DELETE, auditoria, trava otimista, NOTIFY — **testado em PostgreSQL 16**
- [x] Dados iniciais: 4 perfis, 25 permissões, 17 exames com preparo e textos normais, horário seg–sex 13h–17h
- [x] Papéis do banco (`econcenter_app` sem DELETE/DDL)
- [x] config.ini (leitura, cifra DPAPI no 1º uso, gravação atômica) + teste de conexão em 5 passos com códigos de erro
- [x] Login com bloqueio após 5 erros, sessão por estação, encerramento no X
- [x] Implantador do Banco (console): cria banco, aplica migrações, papéis, administrador e config.ini
- [x] Menu principal com permissões; páginas de cada módulo como esqueleto
- [x] Skills: regras do projeto + oficiais do .NET + boas práticas Postgres
- [x] Scripts Inno Setup (rascunho)

## Fase 1 — Fundação (≈1 semana)
- [ ] Primeiro `dotnet restore` no Windows e fixar versões no `Directory.Packages.props`
- [ ] Instalar PostgreSQL no SERVIDOR; rodar o Implantador; configurar `pg_hba.conf` só para a rede da clínica + SSL
- [ ] Configurações → Clínica e profissional (logo, dados), Aparência (cor do menu aplicada ao app)
- [ ] Configurações → Horário (grade semanal) e Exceções
- [ ] Configurações → Conexão com o banco (admin) + "Configurar conexão" no login com senha técnica
- [ ] Usuários: cadastro, perfis e permissões, nova senha, estações conectadas
- [ ] Exames: cadastro, preparo, estruturas com texto Normal
- [ ] Componentes base: lista com "mostrar desativados", botão Desativar/Ativar, confirmação na linha, Desfazer, aviso de conflito de edição

## Fase 2 — Agenda e pacientes (≈1 semana)
- [ ] Agenda (dia/semana), encaixes, urgência, avulso, lápis/lixeira/Desfazer, fins de semana, log de alterações
- [ ] Paciente novo automático; Pacientes com busca, filtros, histórico agrupado; Médicos que encaminham
- [ ] Atualização em tempo real entre computadores (EscutaMudancas)
- [ ] Início: resumo do dia

## Fase 3 — Laudo (≈1–2 semanas) → **MVP em uso na clínica**
- [ ] Fila "Laudar hoje" reordenável, abas por exame, Normal/Alterado, pronto/reabrir, trava em edição
- [ ] Importar imagens (pasta do aparelho / DICOM via fo-dicom), miniaturas, escolher quais vão ao laudo
- [ ] PDF A4 com QuestPDF: página 1 texto com cabeçalho da clínica, página 2 com 1–8 imagens
- [ ] Impressão com prévia; comparar com exames anteriores

## Fase 4 — Financeiro e nota fiscal (≈1 semana)
- [ ] Recebimentos no atendimento, caixa do dia, despesas, lucro por exame
- [ ] NFS-e nacional via provedor (Focus NFe / NFE.io / PlugNotas) — ambiente de homologação primeiro

## Fase 5 — Convênios (≈1–2 semanas)
- [ ] Cadastro + tabela de preços, guias SP/SADT, lotes XML TISS, glosas

## Fase 6 — Integrações e nuvem (≈1–2 semanas)
- [ ] WhatsApp (UAZAPI / Z-API / Meta oficial): confirmação com preparo, lembrete, resultado
- [ ] Google Drive (Drive for desktop espelhando \\SERVIDOR\Econcenter) + backup diário do banco (pg_dump)
- [ ] Link do paciente (serviço Nuvem) com validade
- [ ] Assinatura ICP-Brasil em nuvem (VIDaaS/BirdID)

## Fase 7 — Instaladores e entrega
- [ ] Implantador com assistente visual de 6 passos (protótipo ImplantadorBanco) incluindo PostgreSQL
- [ ] Instalador do Cliente com 5 passos (protótipo InstaladorCliente); certificado de assinatura de código
- [ ] Treinamento da equipe e acompanhamento da 1ª semana
