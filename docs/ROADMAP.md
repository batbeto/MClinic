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

## ✅ Fase 1 — Fundação (pronto em 26/11/2026)
- [x] `dotnet restore` no Windows e versões fixas no `Directory.Packages.props` (sem faixas flutuantes)
- [x] Implantador rodado no PostgreSQL local (porta 5433): bancos `econcenter` e `econcenter_teste` (`tools/implantar-dev.ps1`); opção `--estacao`
- [ ] **Na clínica:** instalar o PostgreSQL no SERVIDOR, rodar o Implantador e configurar `pg_hba.conf` só para a rede + SSL — roteiro em `docs/SERVIDOR.md`
- [x] Migração V003: campos da clínica/profissional, conclusão normal do exame, exceção "urgência", sinal de vida das sessões, regras de senha
- [x] Configurações → Clínica e profissional (logo PNG/JPG até 1 MB, dados, prévia do laudo ao vivo), Aparência (cor do menu aplicada ao app na hora, aviso de cor clara demais, cor no laudo)
- [x] Configurações → Horário (grade semanal tipo Outlook, intervalo, atalhos "Seg a sex 8h–17h" e "Copiar segunda") e Exceções (urgência/plantão, dia extra, fechado)
- [x] Configurações → Conexão com o banco (admin: testar, salvar com DPAPI, gerar config.ini para outro PC) + "Configurar conexão" no login com senha técnica
- [x] Configurações → Imagens (vídeos desligados por padrão, imagens no laudo 1–8)
- [x] Usuários: cadastro, perfis e permissões (Administrador fixo; "Usuários e perfis" só do admin), nova senha provisória (mostrada uma vez, desbloqueia a conta), troca obrigatória no 1º acesso, aba Segurança (tentativas, bloqueio, tamanho mínimo, validade da senha, aviso de sessão dupla), computadores conectados agora
- [x] Exames: cadastro, preparo com prévia do WhatsApp, estruturas com texto Normal (ordenar, desativar), conclusão normal, avulso do balcão vira cadastro ao salvar
- [x] Componentes base: lista com "mostrar desativados", Desativar/Ativar com confirmação na linha, Desfazer, aviso de conflito de edição (trava otimista), abas e itens sem permissão somem
- [x] Testes: regras puras (grade semanal, cores, dinheiro, usuários, política de acesso) + integração no PostgreSQL (`econcenter_teste`, como `econcenter_app`)
- Fica para depois: abas Assinatura digital (Fase 6) e Nota fiscal (Fase 4); "registrar quem *viu* cada paciente/laudo" (LGPD) junto com Pacientes/Laudos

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
