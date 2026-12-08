# Parte 03 — Marina dentro do app (WebView2) e ponte com o C#

> Uma sessão do Claude Code. Comece por `docs/plano/STATUS.md` (notas da parte anterior).
> **Feita em 08/12/2026** (ver STATUS: arquivos, decisões e testes).

## Objetivo
Rodar `motor.js` e `kit.js` **sem reescrever** dentro do app e trocar o `localStorage` do protótipo pelo banco.

## Leia (só isto)
- "Decisão de arquitetura" em `docs/historico/2026-12-07-marina/TAREFA.md`.
- `docs/marina/kit.js`: o objeto `MZ` (funções `ler`, `gravar`, `propostasDe`, `gravarPropostas`, `registrar`,
  `historico`, `revisadas`, `marcarRevisada`, `decidirGuardado`, `pedirAoPC`, `processarPedidos`).
- `src/Econcenter.Desktop/MainWindow.xaml.cs` e `wwwroot/index.html`.
- `docs/marina/mini-dc.js` (como a página de teste desenha as telas do protótipo fora do quadro).

## Faça
1. Copie `docs/marina/motor.js` e `kit.js` para `src/Econcenter.Desktop/wwwroot/js/marina/` (mesmo conteúdo;
   anote no topo de onde vieram). Carregue no `index.html`.
2. `MarinaPonte` (Desktop): objeto .NET exposto ao JS (`DotNetObjectReference`) que implementa as funções de
   armazenamento do `MZ` chamando o `MarinaRepositorio`. Ponto único de troca: um `MZ.armazem` no kit, que no
   protótipo usa `localStorage` e no app usa a ponte (faça a troca por parâmetro, sem duplicar o kit).
3. Microfone: `CoreWebView2.PermissionRequested` libera só `Microphone` para a origem do app.
4. Teste de fumaça: uma página interna "Marina (teste)" que roda os casos principais de `especificacao.js` contra o
   banco de desenvolvimento.

## Pronto quando
No app, uma sugestão criada pelo JS aparece em `marina_propostas`, e confirmar grava `marina_historico`.

## Ao terminar
1. `dotnet build Econcenter.sln` e `dotnet test` verdes; `node docs/marina/testes/especificacao.js` continua 322 de 322
   (mais `cenarios.js`, `aprendizado.js`, `eco.js` se mexeu no `kit.js`/`motor.js`).
2. Commit com mensagem em português começando por `Marina P03: …` e `git push`.
3. Atualize `docs/plano/STATUS.md`: situação **pronta**, data, hash do commit e as **notas para a próxima parte**.
4. Feche a sessão. A próxima começa com `/proxima-parte`.
