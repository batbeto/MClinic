# Parte 04 — Tela Laudos: números e cartões amarelos

> Uma sessão do Claude Code. Comece por `docs/plano/STATUS.md` (notas da parte anterior).
> **Feita em 08/12/2026** (ver STATUS: arquivos, decisões e testes).

## Objetivo
A Doutora vê as sugestões da Marina no laudo e decide.

## Leia (só isto)
- `docs/prototipo/Laudo.dc.html` (referência visual; procure "Linha" e "mz-card").
- `src/Econcenter.Desktop/Componentes/Laudos/EditorLaudo.razor` e `LinhaLaudo.razor`, `Paginas/Laudos.razor`.
- `docs/marina/kit.js`: `dadosLaudo` e `itemProp` (o modelo de tela que o protótipo usa).

## Faça
1. Números discretos nas **estruturas e nas linhas** (só na tela; nunca no texto, no PDF nem no `texto_final`).
2. Cartão amarelo com o número da linha (`numerosSugestoes`): o que vai mudar, de onde veio (PC/celular, voz/clique),
   **Confirmar / Editar / Rejeitar** e "Confirmar e ensinar" quando couber. Linha que vai sair fica riscada.
3. Faixa "N sugestões esperando" + "Confirmar todas as sugestões".
4. Linhas que acabaram de entrar ficam verdes por ~12 s.
5. Histórico do laudo (quem, quando, PC/celular, antes/depois).

## Pronto quando
Os fluxos "confirmar linha", "rejeitar linha", "editar sugestão" funcionam pelos botões, com trava otimista.

## Ao terminar
1. `dotnet build Econcenter.sln` e `dotnet test` verdes; `node docs/marina/testes/especificacao.js` continua 322 de 322
   (mais `cenarios.js`, `aprendizado.js`, `eco.js` se mexeu no `kit.js`/`motor.js`).
2. Commit com mensagem em português começando por `Marina P04: …` e `git push`.
3. Atualize `docs/plano/STATUS.md`: situação **pronta**, data, hash do commit e as **notas para a próxima parte**.
4. Feche a sessão. A próxima começa com `/proxima-parte`.
