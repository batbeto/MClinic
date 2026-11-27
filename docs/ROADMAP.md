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
- Fica para depois: aba Assinatura digital (Fase 6); "registrar quem *viu* cada paciente/laudo" (LGPD) junto com Pacientes/Laudos

## ✅ Mudanças aprovadas pela cliente em 26/11/2026 (laudo estruturado)
Proposta original guardada em `docs/historico/2026-11-26-laudo-estruturado/`.
- [x] Banco: V004 (laudo estruturado, financeiro por período, despesas PAGO/EM ABERTO, sem NF, sem imagens) e V005 (modelos da médica: 531 palavras-chave, 211 conclusões, 43 modelos, 575 linhas; 10 exames novos com preço "a definir"); `laudo_versoes` imutável também por permissão
- [x] Importador dos arquivos da médica em `tools/importar_laudos/`
- [x] Nota fiscal fora do sistema (emitida manualmente): `fin_nf` inativa, 24 permissões em uso, sem menções na tela
- [x] Imagens fora do sistema (impressas pelo aparelho): aba Configurações → Imagens removida; "pasta dos laudos (PDF)"
- [x] Exames com 3 abas: "Exames e modelos" (pop-up com modelos, estruturas, linhas, campos `{cN}` no cursor, palavras-chave, linhas opcionais), "Estruturas e palavras-chave" (catálogo, vínculos entre estruturas, remover/restaurar) e "Conclusões" (biblioteca, por exame, ordem, remover/restaurar)
- [x] Exames → Laudo em tempo real: `LaudoModelosRepositorio` (seletor de modelos, modelo completo, palavras-chave, conclusões) + `pg_notify` ao salvar
- [x] Núcleo do laudo no Core (`Core/Laudo`): campos, preencher, contar vazios, inserir campo no cursor, normalizar, montar o laudo, estimar o espaço na folha — com testes
- [x] Financeiro (dados): resumo, por exame, por dia e relatório do dia, filtro de/até; despesas com situação, editar, excluir/restaurar — com testes de integração
- [x] Skill `econcenter-regras` atualizada
- [x] Médicos: WhatsApp embaixo do telefone e ações empilhadas — feito junto com a tela de Médicos (Fase 2)

## ✅ Fase 2 — Agenda e pacientes (pronta em 27/11/2026)
- [x] V006: médicos (situação, telefone, e-mail), busca de paciente parecido pelo telefone, tempo real nos médicos
- [x] Agenda (dia/semana), horários de 20 min só como referência, vários no mesmo horário, encaixes fora do expediente, urgência, avulso digitado, lápis/lixeira com confirmação na linha → Cancelado com Desfazer, fins de semana/plantões, histórico de alterações (auditoria)
- [x] Paciente novo cadastrado na mesma transação do atendimento + "É esta pessoa?" (mesmo telefone ou nome igual sem acento)
- [x] Pacientes: busca por nome/código/telefone, filtros por exame e data, histórico agrupado, laudo guardado num clique, ficha, desativar/ativar
- [x] Atualização em tempo real entre computadores (`TempoReal` + `EscutaMudancas`): Agenda, Pacientes, Laudos, Início e Formas de pagamento
- [x] **Status do atendimento (V007, aprovado em 27/11/2026)** — proposta em `docs/historico/2026-11-27-status-atendimento/`:
  - Confirmação (à mão): Agendado · Confirmado · Sem resposta · Cancelado; Atendimento: Aguardando · Atendendo · Laudo · Finalizou
  - Na Agenda o chip abre os dois grupos; cada mudança entra no histórico e pode ser desfeita
  - Anda sozinho, só para a frente (`econ.atendimento_avancar`): abrir o paciente em Laudos → Atendendo; laudo pronto/com a médica → Laudo; todos assinados → Finalizou
  - Laudos: fila "A laudar hoje" pelos status Aguardando/Atendendo/Laudo/Finalizou, reordenável (‹ ›); o editor do laudo é da Fase 3
- [x] Formas de pagamento (Configurações, permissão `cfg_pagto`): adicionar, editar, ativar/desativar, ordem, remover com Desfazer
- [x] Agenda: "Registrar pagamento" (forma + valor, já com o total) e "Desfazer pagamento" no particular; convênio é cobrado depois
- [x] Início do banco: exames hoje, sala de espera, laudos para assinar, **Recebido hoje** (`econ.recebido_por_forma`, só Finalizou e pago) com aviso de pago e ainda não finalizado (`vw_pago_nao_finalizado`), próximos pacientes
- [x] Receita do Financeiro conta só atendimentos Finalizou
- [x] Médicos que encaminham: cadastro, situação (parceiro / possível parceiro), busca, pacientes encaminhados (vem da Agenda), WhatsApp embaixo do telefone, ações empilhadas, desativar/ativar
- [x] App mira Windows 10 1809+ (`net10.0-windows10.0.17763.0`), exigência do WebView2
- [x] Testes de regra e de integração da Fase 2 e da V007 no PostgreSQL

## Fase 3 — Laudo estruturado (≈1–2 semanas) → **MVP em uso na clínica** · *aguarda aprovação da cliente para começar*
Sem imagens (são impressas pelo aparelho). Núcleo (`Core/Laudo`) e leitura dos modelos (`LaudoModelosRepositorio`) já prontos.
- [ ] Fila "Laudar hoje" reordenável (‹ ›), uma aba por exame, pronto/reabrir, trava "em edição" entre computadores
- [ ] Seletor "Modelo do laudo" (padrão primeiro); linhas opcionais desmarcadas; "+ Palavra-chave" (próprias + vinculadas); campos `{cN}` como caixas de valor; linhas desligadas só na impressão; removidas somem; considerações em qualquer posição (máx. 600, contador)
- [ ] Conclusão com busca (gerais + do exame) e conclusão sugerida pela palavra-chave
- [ ] "Espaço na folha" (% e páginas, aviso acima de 1 página); recarregar quando outro computador salvar (NOTIFY)
- [ ] Texto final em `laudos.texto_final` + `laudo_versoes` (pronto/assinado/retificado); "Comparar com laudos anteriores"
- [ ] PDF A4 com QuestPDF no visual aprovado (`LaudoPagina1.dc.html`): faixa fina na cor da clínica, logo (ou inicial), título do exame grande sem caixa alta + etiqueta "ULTRASSONOGRAFIA" + técnica, quadro de dados do paciente, estruturas com título pequeno na cor da clínica (2 colunas se > 3), conclusão em destaque com barra lateral, rodapé com código e página
- [ ] Regras do PDF: margens fixas; nenhuma frase cortada entre páginas; título de estrutura nunca sozinho no pé; "CONCLUSÃO" nunca separada do texto; da página 2 em diante cabeçalho curto (paciente, exame, "Continuação") e "Página X de Y"; quebra por caractere quando a palavra não cabe na coluna
- [ ] Impressão com prévia

## Fase 4 — Financeiro (≈1 semana) · sem nota fiscal (emitida manualmente)
- [x] Dados: receita e quantidade de atendimentos/exames por período (de/até, padrão mês atual), por exame, por dia e relatório do dia; despesas PAGO/EM ABERTO
- [ ] Tela Financeiro (protótipo `Financeiro.dc.html`): recebimentos no atendimento, caixa do dia, relatório por período, despesas (editar, excluir/restaurar) — sem custo, lucro ou margem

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
