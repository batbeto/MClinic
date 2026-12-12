# Parte 07 — Marina em miniatura no canto e comandos de voz

> Uma sessão do Claude Code. Comece por `docs/plano/STATUS.md` (notas da parte anterior).

## Objetivo
A Marina discreta no canto superior direito da tela Laudos, ouvindo e entendendo todo o catálogo de comandos.

## Leia (só isto)
- `docs/marina/COMANDOS.md` (catálogo) e `docs/marina/LEIA-ME.md` (seções de 07/12 à noite).
- `docs/prototipo/Laudo.dc.html`: o bloco do canto (`mz-canto`) e a tela cheia (`mz-palco`).
- `docs/marina/kit.js`: `processar`, `comandosGerais`, `comandosEspec`, `juntarFala`, `limparJuntada`, `limparEco`.

## Faça
1. Componente do canto (rosto 46 px, estado, última fala num balão curto, ⋯ com texto/histórico/desfazer;
   tocar no rosto amplia). O laudo ocupa a tela.
2. Reconhecimento de voz no WebView2 (precisa de internet); juntar a fala e responder depois de ~1,2 s de silêncio;
   "pare" na hora; a fala da Doutora interrompe a da Marina; ignorar a voz da própria Marina (eco das caixas).
3. Todos os comandos do `COMANDOS.md` funcionando no app (o kit já faz; aqui é ligar na tela e no banco).
4. Listas numeradas na tela (até 12 por página), **sem ler**; texto livre só com "escreve".
5. **Ligar/desligar** (especificação técnica §3): botão ⏻ discreto no topo + voz ("Marina, desativar", "quero trabalhar
   manualmente", "Marina, ativar"). Desligada: não interpreta nada, não sugere; os botões do laudo continuam; religar não
   mexe no que foi feito à mão. Estado por usuário.
6. Conversa no consultório (§18): só age quando chamada ou com o laudo aberto; ignora a própria voz; na dúvida, pergunta.
7. Rode a página de teste e o app lado a lado com as frases do `COMANDOS.md`.

## Ao terminar
1. `dotnet build Econcenter.sln` e `dotnet test` verdes; `node docs/marina/testes/especificacao.js` continua 322 de 322
   (mais `cenarios.js`, `aprendizado.js`, `eco.js` se mexeu no `kit.js`/`motor.js`).
2. Commit com mensagem em português começando por `Marina P07: …` e `git push`.
3. Atualize `docs/plano/STATUS.md`: situação **pronta**, data, hash do commit e as **notas para a próxima parte**.
4. Feche a sessão. A próxima começa com `/proxima-parte`.

## Feito (08/12/2026)
- Canto do protótipo no app (`build_app.py` → `canto.js`, `mini-dc.js`), `tela.js` com os ganchos e a espera do laudo novo.
- `Laudos.razor`: abre o canto para quem tem `marina_usar`; manda o laudo e a fila (`TelaKit`); `Focar`, `Comecar`, `Finalizar`,
  `Imprimir`, `Mudou` com os caminhos dos botões. ⏻ e mãos livres por usuário (ponte).
- Junto, pedido do Adalberto: a **base de conhecimento** (modelos, palavras-chave, conclusões; sem paciente nem financeiro) vai no
  Implantador e povoa o banco da clínica na implantação (`BaseConhecimento`, `database/conhecimento/base-conhecimento.json`).
- Testes: `BaseConhecimentoTestes` (2 + 3 de banco), `MarinaCantoTestes` (3), `docs/marina/testes/tela.js` (26).
