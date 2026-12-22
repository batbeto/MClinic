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
  - Anda sozinho, só para a frente (`econ.atendimento_avancar`): botão "Começar atendimento" em Laudos → Atendendo; laudo pronto/com a médica → Laudo; todos assinados → Finalizou
  - Laudos: fila "A laudar hoje" pelos status Aguardando/Atendendo/Laudo (Finalizou fica só na Agenda e no Início), reordenável (‹ ›); o editor do laudo é da Fase 3
- [x] Formas de pagamento (Configurações, permissão `cfg_pagto`): adicionar, editar, ativar/desativar, ordem, remover com Desfazer
- [x] Agenda: "Registrar pagamento" (forma + valor, já com o total) e "Desfazer pagamento" no particular; convênio é cobrado depois
- [x] Início do banco: exames hoje, sala de espera, laudos para assinar, **Recebido hoje** (`econ.recebido_por_forma`, só Finalizou e pago) com aviso de pago e ainda não finalizado (`vw_pago_nao_finalizado`), próximos pacientes
- [x] Receita do Financeiro conta só atendimentos Finalizou
- [x] Médicos que encaminham: cadastro, situação (parceiro / possível parceiro), busca, pacientes encaminhados (vem da Agenda), WhatsApp embaixo do telefone, ações empilhadas, desativar/ativar
- [x] App mira Windows 10 1809+ (`net10.0-windows10.0.17763.0`), exigência do WebView2
- [x] Testes de regra e de integração da Fase 2 e da V007 no PostgreSQL

## Fase 3 — Laudo estruturado → **MVP em uso na clínica** · *em andamento (aprovada em 27/11/2026)*
Sem imagens (são impressas pelo aparelho).
- [x] Fila "A laudar hoje" pelos status Aguardando/Atendendo/Laudo (Finalizou sai da fila; "Finalizados hoje ▸" abre para rever), reordenável (‹ ›); abrir o paciente só mostra; "Começar atendimento" → Atendendo; Aguardando mostra o resumo (chegou às HH:MM, exames) e o botão; "Desfazer" volta para Aguardando com a hora da chegada; cartão mostra "chegou HH:MM"
- [x] Uma aba por exame; laudo criado do modelo padrão (opcionais desmarcadas); seletor "Modelo do laudo" (trocar guarda o anterior como removido); "Com estrutura" / "Texto livre"
- [x] Linhas com campos `{cN}` como caixas de valor (número, texto, escolha com padrão); "Imprimir" por linha e por estrutura; "+ Palavra-chave" (próprias + vinculadas); "+ Linha nova"; "+ consideração aqui"; considerações no início e antes da conclusão (máx. 600, contador); estrutura só deste laudo; remover o que foi incluído por engano
- [x] Conclusão com sugestões das palavras-chave usadas e busca na biblioteca (gerais + do exame)
- [x] Salvo automaticamente; trava "em edição" entre computadores (só leitura para os outros; vence em `laudo.trava_minutos`)
- [x] "Espaço na folha" (% e páginas, aviso acima de 1 página) e prévia do texto ao vivo
- [x] Pronto → texto em `laudos.texto_final` + `laudo_versoes` e atendimento em Laudo; reabrir; enviar para a médica; assinar (manual) → Finalizou; retificar assinado (`ld_retificar`): o texto assinado fica em `laudo_versoes`, o atendimento volta para Laudo e finaliza de novo ao reassinar; Paciente › laudo guardado › "Abrir em Laudos" (outros dias)
- [x] "Comparar com laudos anteriores" (mesmo exame ou todos, lado a lado)
- [x] PDF A4 com QuestPDF no visual aprovado (`LaudoPagina1.dc.html`): faixa na cor da clínica, logo ou inicial, título grande sem caixa alta + "ULTRASSONOGRAFIA" + técnica, quadro do paciente, estruturas em 2 colunas equilibradas se > 3, conclusão com barra lateral, rodapé com código e "Página X de Y"; da página 2 em diante cabeçalho curto com "Continuação"; frase nunca cortada; título de estrutura nunca sozinho; CONCLUSÃO inteira
- [x] Prévia de impressão (páginas em imagem) e "Abrir PDF para imprimir" (um laudo ou todos do atendimento)
- [ ] Teste na clínica com a médica (ajustes de texto e de espaçamento da folha)
- [ ] Guardar o PDF na pasta do servidor (`\\SERVIDOR\Econcenter`) (`laudos.pdf_caminho`) para o link do paciente (Fase 6)

## Marina — assistente de voz da médica · *pronta no app (12/12/2026); falta o teste na clínica com a Doutora*
- [x] Protótipo: `docs/marina` (motor, kit, página de teste de voz) e telas `Laudo`/`Marina` em `docs/prototipo`
- [x] Especificação funcional da cliente: `docs/marina/ESPECIFICACAO.md` (mapa de cada seção para o protótipo)
- [x] Teste automático: `node docs/marina/testes/especificacao.js` (214 verificações) + cenários, aprendizado e eco
- [x] Catálogo de comandos de voz: `docs/marina/COMANDOS.md`
- [x] Rascunho de banco `docs/marina/V013__marina.rascunho.sql` (testado sobre V001–V012; **não mover** antes da aprovação)
- [x] Aprovação da cliente
- [x] Desenvolvimento em partes (uma por sessão): `docs/plano/COMECE-AQUI.md` · andamento em `docs/plano/STATUS.md` —
      partes 00 a 10 e 12 prontas: banco V013, repositório, ponte, sugestões e botões na tela Laudos, revisão/confirmar/imprimir,
      Marina no canto, tempo real, **celular da Dra.** (nuvem cifrada de ponta a ponta) e a **voz da Dora** (grátis, no aparelho)
- [ ] Ativar os testes no CI: copiar `tools/ci/testes.yml` para `.github/workflows/` (GitHub Actions: `dotnet test` + `docs/marina/testes/*.js`)
- [ ] Teste na clínica com a Doutora (anotar os ajustes como novas partes no STATUS)
- [ ] Decidir §15 (modelo de IA principal + OmniRoute e quais provedores podem receber dados de saúde) — Parte 11 espera a decisão

## Fase 4 — Financeiro · sem nota fiscal (emitida manualmente) · *em andamento (tela pronta em 27/11/2026)*
- [x] Dados: receita e quantidade de atendimentos/exames por período (de/até, padrão mês atual), por exame, por dia e relatório do dia; despesas PAGO/EM ABERTO
- [x] Tela Financeiro (protótipo `Financeiro.dc.html`): período de/até (abre no mês atual) com atalhos e "Comparar com outro período" (mês anterior / ano passado); cartões Receita · Atendimentos · Exames com variação; abas Resumo (gráfico por dia até 45 dias ou por mês, clicável; caixa de hoje por forma; a receber de convênios), Por exame (qtd, receita, % e comparação), Relatório detalhado (por atendimento, um dia ou o período) e Despesas (lançar, editar, PAGO ⇄ EM ABERTO com Desfazer, excluir = desativar com Desfazer, restaurar, filtro e totais pelo vencimento) — sem custo, lucro ou margem
- [x] PDF A4 do relatório detalhado e "Fechar caixa do dia" (caixa por forma + atendimentos do dia), QuestPDF
- [x] Permissões: `fin_ver` (receita e relatórios), `fin_caixa` (caixa do dia), `fin_desp` (despesas)
- [x] Testes: relatório/caixa/convênios só com Finalizou, despesas pelo vencimento e troca de situação, PDF
- [ ] Conferir a tela no app com dados reais da clínica

## Fase 5 — Convênios · *em andamento (tela pronta em 27/11/2026)*
- [x] V008/V009: guia SP/SADT por exame que nasce sozinha da Agenda (`econ.guias_sincronizar`): autorizada se o convênio não exige senha ou já tem senha; cancelou/faltou → sai (ativo = false); Finalizou → realizada; em lote em diante a Agenda não mexe. Convênio com forma de envio; médico com CRM/UF
- [x] Aba Convênios (`cv_cad`): cadastro (ANS, código do prestador, prazo, envio, autorização, versão TISS), desativar/ativar, tabela de preços com TUSS e valor (a Agenda usa o valor)
- [x] Aba Guias (`cv_guias`): filtros e busca; registrar senha, marcar realizada, pôr/tirar do lote, paga, glosa (total/parcial), recurso — tudo com Desfazer; editar carteirinha, validade, nº na operadora, senha, TUSS
- [x] Aba Faturamento e glosas (`cv_fat`): lotes por convênio e mês; "Gerar XML TISS" (ENVIO_LOTE_GUIAS SP/SADT, ISO-8859-1, hash MD5; aponta o que falta no cadastro); "Enviar" com protocolo (Desfazer); lote pago / pago com glosa sozinho; glosas para resolver
- [x] Testes: preços, guias seguindo o atendimento, lote → envio → glosa → recurso → pago, XML
- [ ] Validar o XML no validador TISS de cada operadora (o arquivo não foi conferido contra o XSD oficial da ANS); CNES e CBO saem como "não informado"
- [ ] Conferir a tela no app com os convênios reais da clínica

## Fase 6 — Integrações e nuvem · *em andamento (código pronto em 27/11/2026; falta testar com contas reais)*
- [x] V010: mensagens viram conversas (entrada/saída, fila pendente → enviando → enviada/entregue/lida/falhou), mensagens padronizadas (`modelos_mensagem`) com variáveis automáticas ({paciente}, {data}, {hora}, {exames}, {preparo}, {link}, {codigo}…) e campos {c1}…{cN} digitados na hora; permissão `wa_atender`
- [x] WhatsApp (UAZAPI / Z-API / API oficial da Meta, com modelo aprovado): Integrações › WhatsApp (tokens cifrados AES-GCM no banco, teste de envio) e envios automáticos: confirmação ao marcar (com preparo), lembrete na véspera (hora configurável), resultado pronto, paciente faltou — só para o que for marcado depois de ligar
- [x] Tela WhatsApp: lista de conversas (não lidas, "pediu para remarcar", "envio com falha"), conversa com status ✓/✓✓/lida e "Tentar de novo", envio com mensagem padronizada (campos {cN} + prévia) ou texto livre, cadastro das mensagens padronizadas (+ campo, variáveis, envio automático, modelo da Meta), nova conversa por paciente ou número
- [x] Carteiro (todo computador, a cada 30 s, fila com SKIP LOCKED): cria automáticas, envia a fila e busca na nuvem as respostas; "1" confirma o atendimento, "2" marca pedido de remarcar
- [x] Serviço na nuvem (Econcenter.Nuvem): webhooks dos 3 provedores (Meta com X-Hub-Signature-256), fila de eventos para o app, link do paciente com código de 6 números, validade (30 dias), bloqueio após 5 erros; ver `docs/nuvem/LEIA-ME.md`
- [x] Laudos › entrega: PDF guardado em `\\SERVIDOR\Econcenter\Laudos\AAAA\MM` (`laudos.pdf_caminho` + SHA-256), "Enviar link pelo WhatsApp", "Enviar PDF pelo WhatsApp", "Tirar link do ar"; laudo enviado fica "entregue"
- [x] Assinatura digital (Configurações › Assinatura, `cfg_ass`): ICP-Brasil em nuvem (VIDaaS / BirdID: CPF + código do app) ou A1/A3 instalado no Windows; PDF em PAdES (ETSI.CAdES.detached, atualização incremental) guardado na pasta do servidor; entrega usa sempre o arquivo assinado
- [x] Google Drive: pasta do servidor espelhada pelo Drive para computador e/ou API (OAuth de app de computador): copiar laudos assinados (organização por paciente/ano/exame) e as cópias do banco
- [x] Cópias de segurança: pg_dump cifrado (AES-256-GCM, senha das cópias), a cada 4 h e às 20 h (ou 1 h / diário), 30 diárias + 12 mensais, só no computador escolhido (SERVIDOR); "Fazer cópia agora" e "Restaurar uma cópia" (gera o .backup para o pg_restore)
- [x] Testes: regras, provedores e PSC com HTTP falso, webhooks, PAdES conferido com CMS, cópia cifrada/adulterada/cortada, retenção, fila/automáticas/respostas e entrega no PostgreSQL
- [ ] Testar com as contas reais: provedor de WhatsApp, serviço na nuvem publicado (HTTPS), Google Cloud (OAuth) e certificado da médica (VIDaaS/BirdID ou A1/A3); validar o PDF assinado no Validador ITI (validar.iti.gov.br)
- [ ] gov.br (assinatura avançada) não entrou: o CFM pede ICP-Brasil para documento médico
- [x] V011: imagem de fundo da tela de login (Configurações › Aparência, PNG/JPG até 3 MB, com Desfazer; a auditoria registra só "(imagem)"); crédito de quem construiu o sistema no login e no rodapé do menu (nome e CNPJ do MEI, sem CPF)

## Fase 7 — Instaladores e entrega · *em andamento (código pronto em 27/11/2026; falta gerar e testar numa máquina limpa)*
- [x] Implantador com assistente visual de 6 passos (WPF, protótipo ImplantadorBanco): nova instalação ou atualizar estrutura (com cópia antes); usa o PostgreSQL instalado ou instala o que vem junto (`installer/redist`); libera só a rede da clínica (pg_hba `samenet` + scram-sha-256, listen), firewall só rede privada/domínio, compartilha `C:\Econcenter\Arquivos` como `\\SERVIDOR\Econcenter`, cópias neste computador, administrador e senha técnica; config.ini em `C:\ProgramData` e `C:\Econcenter\Instaladores`; "Tentar de novo" reaproveita a senha do app gerada. Linha de comando continua igual (`tools/implantar-dev.ps1`)
- [x] Instalador do Cliente com 5 passos (protótipo InstaladorCliente): o Inno Setup copia o app (self-contained), atalho e WebView2 (se faltar); no 1º uso o assistente do app pede o nome e o local do computador, acha o servidor (config que veio junto, pasta Instaladores ou pendrive), testa a conexão (5 passos + pasta dos laudos), grava o config.ini com o nome DESTE computador e a senha cifrada (DPAPI) e registra a estação (V012 `estacoes.local`) — corrige o config.ini do servidor indo igual para todos os computadores
- [x] `tools/publicar-instaladores.ps1`: publica, assina (signtool, SHA-256 + carimbo de tempo, se houver certificado) e compila os dois instaladores; `installer/LEIA-ME.md`
- [x] Guia rápido da equipe (`docs/treinamento/GUIA-RAPIDO.md`) e `docs/SERVIDOR.md` atualizado
- [ ] Comprar o certificado de assinatura de código e gerar os instaladores assinados
- [ ] Testar os dois instaladores numa máquina Windows limpa (servidor + 1 cliente) antes da clínica
- [ ] Treinamento da equipe e acompanhamento da 1ª semana

## Plano "nota 9+" (auditorias de 17/12/2026) — Fase 1: segurança do laudo · *em andamento*
Plano completo: aba "Plano para nota 9+" do relatório antes × depois. Seis fases com portão; esta é a 1ª.
- [x] **Parte A — o banco garante sozinho (V014)**: cadeia paciente → atendimento → exame → laudo com chaves compostas (o banco recusa o exame de um paciente no atendimento de outro, F13); `laudos.id_publico` aleatório para links; linhas, estruturas e sugestões da Marina sempre do mesmo laudo; ciclo do laudo com só as mudanças previstas (`econ.laudo_transicao_valida` = `Core/Laudo/CicloLaudo.cs`, ECON-LAU-02); conteúdo travado fora do rascunho, inclusive gravando direto no banco (F09, ECON-LAU-04); paciente e exame não trocam depois de pronto (ECON-LAU-03); a Marina só sugere em laudo em elaboração
- [x] Regras puras no Core para a tela da parte B: `TermosCriticos` (lado, negação e medida para destacar), `ConferenciaLaudo` (lado trocado, frase repetida, conclusão com lado sem estrutura) e `NomesParecidos` (homônimos do dia)
- [x] Testes de banco rodam também fora do Windows (`ECON_TESTE_CS`); 17 testes novos (F05 dois PCs marcando pronto, F09, F13, ciclo do banco = ciclo do app)
- [x] **V015 — correções da auditoria hostil da V014**: a situação do laudo só muda pela função `econ.laudo_mudar_situacao` (o app perdeu o UPDATE direto da coluna; a função confere a permissão do usuário da sessão, exige motivo para reabrir e grava em `laudo_transicoes`, só inclusão); laudo fora do rascunho não troca de paciente nem desativado, e assinado não é desativado; edição e mudança de situação não se atropelam (FOR SHARE / FOR UPDATE); dados antigos inconsistentes listados em `integridade_pendencias`; tela pede o motivo ao reabrir. 6 testes novos, todos com o usuário real do app (324 no total). Limite: o banco confia no `econ.usuario_id` que o app define; quem tiver a senha do `econcenter_app` pode se passar por outro usuário
- [x] **V016 — segunda auditoria**: identidade do laudo (paciente, atendimento, exame) travada para sempre depois da primeira saída do rascunho, inclusive retificando (`laudos.identidade_travada`); papéis com atributos explícitos a cada implantação (sem SUPERUSER/CREATEROLE/CREATEDB/REPLICATION/BYPASSRLS, app sem participação em outro papel), funções sem EXECUTE para PUBLIC; testes de concorrência com barreira real (espera o bloqueio no `pg_stat_activity`). 326 testes
- [x] **V017 — identidade autenticada no banco** (terceira auditoria): a senha é conferida pelo banco (`econ.entrar`; o app manda a chave PBKDF2 e o banco guarda só o SHA-256 dela), que devolve um código de sessão; cada conexão é ligada à sessão (`econ.usar_sessao`) e `econ.usuario_atual()` vem só dela — o GUC `econ.usuario_id` não vale mais; tentativas e bloqueio no banco; usuários, perfis e permissões só com sessão de quem tem `cfg_users` (a pessoa troca a própria senha); sessões e registros de login só pelas funções; celular pela sessão do PC + celular ativo (`econ.usar_sessao_celular`). Testes entram de verdade com o usuário `testes` (só no banco de testes). 330 testes. Limite declarado: quem tem sessão válida no PC da ponte pode agir como o dono de um celular ativo — próximo passo: sessão própria emitida para cada celular
- [x] **V018 — quarta auditoria** (V017 reprovada, 3,4): `econ.vincular_conexao` deixou de ser SECURITY DEFINER (o app podia ligar a conexão à sessão de qualquer pessoa); funções privilegiadas liberadas ao app só por lista fechada em `papeis_e_permissoes.sql`; ponte do celular só age como o dono se ele mesmo estiver no PC; sessão vale com sinal nos últimos 15 minutos (`econ.sinal`, o app não altera mais `sessoes`); login inexistente não se revela pelo salt. 6 testes de ataque (336 no total)
- [x] **V019 — quinta auditoria** (V018: 5,8): sessão presa ao endereço de rede do login (código capturado não serve em outro computador; `econ.mesma_maquina`); o app não lê mais `senha_hash` nem `token_hash` (leitura por coluna); testes do código roubado vindo de outro endereço, das colunas fechadas e do sinal real do app (339 testes)
- [x] **V020 — sexta auditoria** (V019: 6,0): credencial própria de cada computador (segredo de 32 bytes cifrado com DPAPI; o banco guarda só o SHA-256) provada a cada conexão nova por desafio de uso único preso à conexão — o código da sessão sozinho não liga nada, nem atrás do mesmo IP/NAT/VPN/socket; login por desafio e resposta no estilo SCRAM (a chave PBKDF2 não trafega mais); `econ.revogar_dispositivo` (cfg_users) derruba as sessões do computador na hora; contador de erros de senha em sequência (não volta com ROLLBACK). Testes: código roubado no mesmo endereço, resposta e chave capturadas, prova do computador capturada, revogação, troca de pessoa em paralelo no pool, bloqueio com ROLLBACK (349 testes)
- [x] **V021 — sétima auditoria** (V020: 4,5): desafio de uso único mesmo com ROLLBACK (número em sequência por faixa de conexão); `usuarios` com privilégio mínimo (o app altera só nome, login, perfil e ativo; senha e desbloqueio só por `econ.redefinir_senha` e `econ.trocar_minha_senha`; trigger de desbloqueio removido); conexão devolvida ao pool sem identidade (marca na sessão do PostgreSQL, limpa pelo DISCARD ALL); revogar encerra as conexões do computador (`pg_terminate_backend`). Testes: replay com ROLLBACK (login e computador), alteração direta de usuários, zerar bloqueio, revogação contra REPEATABLE READ, pool fora do app, logins simultâneos, funções privilegiadas sem sessão, DPAPI real no Windows (358 testes)
- [x] **V022 — correções da auditoria V020+V021** (REPROVADO, 3 P1): RLS por sessão provada em todas as tabelas (`econ.usuario_atual()` privilegiada; marca da ligação ilegível); `seguranca.*` só com cfg_users e limites do bloqueio fixos no banco (3–10 erros, ≥5 min); TLS obrigatório com VerifyFull e certificado da clínica (Implantador + Instalador do Cliente); celulares, usuários e troca de senha só por funções (prova da senha atual); revogação travada (FOR SHARE); bloqueio por origem; sequências sem corrida; papel `econcenter_copia` para o pg_dump (a cópia estava quebrada desde a V019). Ver `docs/IMPLANTACAO-V022.md` (374 testes)
- [ ] Tela Configurações → Computadores (listar e revogar; hoje só pela função do banco)
- [ ] **Próximos**: bloqueio de tela (decisão da cliente); credencial própria guardada no celular; cópias rodando no servidor (tarefa do Windows) em vez de depender de alguém logado; avaliar Argon2id
- [ ] **Parte B — tela**: faixa fixa com paciente, atendimento e exame; trocar de exame zera a edição e a Marina; termos críticos destacados; conferência antes de aprovar com os alertas; homônimos do dia com data de nascimento; prévia do PDF com paciente e exame em destaque
- [ ] **Parte C — assinatura, emissão e entrega como dimensões separadas** e "assinatura invalidada" (depende da decisão sobre o certificado digital da Dra.)
