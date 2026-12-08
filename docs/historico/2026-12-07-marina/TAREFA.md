# Marina — tarefa para executar no Claude Code **depois da aprovação da cliente**

> Preparada em 07/12/2026. **Não comece antes de a Dra. Creuzelina aprovar o protótipo** (Fase 3 só com aprovação).
> Quando aprovar, anote a data no topo deste arquivo e em `docs/ROADMAP.md`.

**Leia antes:** `CLAUDE.md`, a skill `econcenter-regras`, `docs/marina/ESPECIFICACAO.md` (com o mapa
especificação → protótipo no fim), `docs/marina/LEIA-ME.md` e as telas `docs/prototipo/Laudo.dc.html` e
`docs/prototipo/Marina.dc.html` (celular). O protótipo é a referência de comportamento.

**Biblioteca central:** antes de escrever qualquer peça, consulte `C:\Users\Adalberto\Projects\biblioteca\README.md`.
O módulo `js/alteracoes-provisorias.js` tem os mesmos estados das sugestões; `js/assistente-voz.js` e
`js/conversa-ptbr.js` são as versões genéricas da voz e da conversa. Não reescreva o que já funciona no Econcenter.

**Como trabalhar:** em etapas. Ao fim de cada parte: `dotnet build`, `dotnet test` (integração no PostgreSQL local,
**porta 5433**), `node docs/marina/testes/especificacao.js` (tem de continuar 204 de 204), commit e `git push`.
Regras invioláveis da skill continuam valendo (nada se apaga, IDs a partir de 0, PREFIXO-000000, trava otimista,
sem IP na tela, sem ON CONFLICT).

---

## Decisão de arquitetura (reaproveitar o protótipo)
O app é Blazor Hybrid: as telas rodam num **WebView2 (motor do Edge)**. Por isso:
- `docs/marina/motor.js` e `docs/marina/kit.js` rodam **sem reescrever** dentro do WebView, como `wwwroot/js/marina/*.js`.
- O que hoje é `localStorage` no protótipo (`MZ.ler` / `MZ.gravar`, chaves `econ.marina.*`) vira chamada para o C#
  por JS interop (`DotNetObjectReference`), que grava no PostgreSQL. Ponto único de troca: o objeto `MZ`.
- **Voz da Francisca no app (pedido da cliente):** o WebView2 **não** traz as vozes "Online (Natural)" do Edge.
  Para garantir a Francisca, o app fala com a voz neural da Microsoft **`pt-BR-FranciscaNeural`** (Azure AI Speech,
  SDK `Microsoft.CognitiveServices.Speech`), chamada pelo C# (`IVozMarina.FalarAsync`), e o JS só pede para falar.
  A chave do Azure fica cifrada (`CofreSegredos`), nunca em texto. Sem internet ou sem chave: usar a melhor voz
  feminina local do Windows e avisar uma vez. A Thalita nunca é usada. Custo: o plano gratuito cobre 0,5 milhão de
  caracteres/mês (conferir na contratação). Decisão pendente: conta do Azure em nome da clínica.
- O WebView2 pede permissão de microfone: tratar `CoreWebView2.PermissionRequested` liberando só `Microphone` para
  a origem do app. O reconhecimento de voz do WebView2 também precisa de internet; se cair, a Marina avisa e a
  Doutora digita.

## Parte 0 — Preparação
1. `git pull`, `git status` limpo, `dotnet build` e `dotnet test` verdes.
2. Conferir que a última migração aplicada é a **V012**.

## Parte A — Banco
- Mover `docs/marina/V013__marina.rascunho.sql` para `database/migrations/V013__marina.sql`
  (já testado sobre V001–V012 em PostgreSQL 16, em 07/12/2026). Conteúdo: `celulares`, `marina_propostas`
  (provisórias: pendente/confirmada/rejeitada/desfeita + `editada`), `marina_historico` (imutável),
  `laudo_estruturas.revisada_em/por`, `laudo_impressoes` (preparado/solicitado/enviado/concluído/falhou, só depois
  do exame confirmado), `marina_apelidos`, `marina_frase_usos`, permissão `marina_usar`.
- `BancoEconcenter.VersaoEsperada = 13`; ajustar o teste das migrações embutidas.
- Testes de integração: sugestão decidida não muda; histórico não muda; impressão bloqueada com laudo em rascunho;
  nada se apaga.

## Parte B — Serviços (.NET)
1. `MarinaRepositorio` (Dados): propor, editar, confirmar, rejeitar, desfazer, restaurar, revisar estrutura,
   listar pendentes, histórico. Cada decisão numa transação: aplica em `laudo_linhas`, grava `marina_historico`
   com o conteúdo anterior (`antes`), marca a sugestão. **Trava otimista** pela `versao_linha` da sugestão: se a
   Dra. decidiu sobre uma versão velha → `ConflitoEdicaoException` (o protótipo chama isso de "assinatura").
2. `MarinaPonte` (Desktop): o objeto exposto ao JS que implementa `MZ.ler/gravar/propostasDe/gravarPropostas/
   registrar/historico/revisadas/marcarRevisada/decidir/processarPedidos`, chamando o repositório.
3. Tempo real: `EscutaMudancas` já existe; ao chegar `marina_propostas`/`marina_historico` do laudo aberto,
   recarregar as sugestões (é o que o `storage` event faz no protótipo).
4. Aprendizado: `revisar` só depois de "Confirmar exame" (conteúdo aprovado, §14); apelidos e usos nas tabelas da V013.

## Parte C — Tela Laudos (desktop) — seguir `docs/prototipo/Laudo.dc.html`
- Números discretos nas **estruturas e nas linhas** (só na tela; nunca no texto, no PDF nem no `texto_final`).
- Cada **cartão amarelo tem número de linha** (`MZ.numerosSugestoes`): a linha que ele muda, ou o próximo número
  livre se cria texto novo. Voz: "confirmar linha 3", "rejeitar linhas 3 e 7".
- Voz com pergunta antes (a Marina nunca decide sozinha): "confirmar laudo" e "imprimir o laudo (na impressora X)";
  "confirmar revisão da estrutura 2", "confirmar todas as revisões".
- Cartões amarelos (Confirmar / Editar / Rejeitar / Confirmar e ensinar), faixa "N sugestões esperando".
- "Marcar como revisada" por estrutura (perde a marca se a estrutura mudar).
- Botão **"Confirmar exame"** bloqueado enquanto houver sugestão pendente; registra `finalizar` no histórico.
  A Marina nunca finaliza: "salvar e finalizar" por voz só explica.
- Cartão **Imprimir**: só depois de confirmar; impressoras da rede (sem IP); estados em `laudo_impressoes`;
  nunca escrever "impresso" quando só foi enviado. O PDF do QuestPDF já não tem números nem amarelo — conferir.
- **O laudo ocupa a tela; a Marina é uma miniatura discreta no canto superior direito** (rosto 46 px, estado e a
  última fala num balão curto; ⋯ abre texto/histórico/desfazer; tocar no rosto amplia). Linhas que acabaram de
  entrar ficam verdes por ~12 s, para a Doutora acompanhar.
- **Botões pequenos no corpo do laudo** (`+` estrutura no começo; `+` linha no fim e `+ Estrutura` no cabeçalho;
  `+` `✎` `×` em cada linha). Ação da própria Doutora: aplica direto, grava `marina_historico` com origem
  `clique` e o conteúdo `antes`, e "desfaz" volta (`MZ.inversa`). No celular vira pedido ao PC.
- Voz: juntar os pedaços da fala e responder só depois de ~1,2 s de silêncio (`juntarFala`); "pare" é imediato.
  Filtro de eco só enquanto a Marina fala e 3 s depois. "listar tudo do X" (até 8 opções); "rejeitar linha" sem
  número pergunta qual quando há mais de uma.
- Conclusão com `+` e `✎`; as caixas de edição (linhas e conclusão) têm a **pesquisa manual no banco** com as
  mesmas regras da tela Laudos (frases da estrutura; conclusões do exame a partir de 2 letras; "sugestões das
  frases usadas"). Reaproveitar o mesmo componente de pesquisa da tela Laudos, não duplicar.
- Voz: "editar" / "editar linha N" / "editar linha N para …". "Desfaz" volta **qualquer** ação do laudo, um passo
  por vez, a partir de `marina_historico` (rejeitar e confirmar devolvem a sugestão ao amarelo).
- **Comandos:** implementar todos os de `docs/marina/COMANDOS.md` (o mesmo catálogo está em `MZ.COMANDOS`). Regra: a Marina
  não lê nada sozinha; listas (até 12 por página) aparecem numeradas na tela, e ela só lê quando pedido. A fala da
  Doutora interrompe a da Marina (barge-in). Texto livre só entra no laudo com "escreve"/"anota"/"coloca".
- Resumo, histórico e "esperando a Doutora" na folha do canto.

## Parte D — Celular
- Três abas (`docs/prototipo/Marina.dc.html`): **Marina** (tela cheia, mãos livres, sem caixa de texto), **Laudo**
  (laudo completo numerado com o amarelo, Marcar revisada, Confirmar exame, Marina pequena no canto e caixa de
  texto) e **Histórico**. A mesma visão "Laudo" aparece na folha Resumo da Marina no PC.
- Página da Marina no celular = `docs/prototipo/Marina.dc.html`, servida pelo `Econcenter.Nuvem` (HTTPS) para
  celulares autorizados (`celulares`, token só com hash). O celular **não aplica** decisões: manda pedido ao PC
  (`marina_propostas`/histórico) e o PC aplica; conflito volta como aviso (§18).
- A aba Laudo do celular usa a mesma visão do PC, com os botões `+` `✎` `×`.

## Parte E — IA principal + OmniRoute (§15) — **aguarda decisão da cliente**
- Hoje a Marina é local (regras + rede de uma camada sobre o banco da Dra.): não envia nada para fora.
- Antes de ligar qualquer modelo externo: decidir o modelo principal e quais provedores do OmniRoute podem receber
  dados de saúde (LGPD); nunca enviar nome, CPF ou código do paciente. Guardar a escolha em `configuracoes`.

## Parte F — Testes e entrega
- Portar os cenários de `docs/marina/testes/especificacao.js` para rodar no CI (Node) e criar os testes xUnit do
  repositório. Rodar também `cenarios.js`, `aprendizado.js`, `eco.js`.
- Atualizar `docs/ROADMAP.md` e `docs/treinamento/GUIA-RAPIDO.md` (comandos de voz da Marina).
