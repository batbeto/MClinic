# Parte 06 — Revisão, Confirmar exame e impressão

> Uma sessão do Claude Code. Comece por `docs/plano/STATUS.md` (notas da parte anterior).
> **Feita em 08/12/2026** (ver STATUS: arquivos, decisões e testes).

## Objetivo
Fechar o exame com segurança.

## Leia (só isto)
- `docs/marina/ESPECIFICACAO.md`: §17 (confirmação por estrutura e confirmação final do exame) e §19 (impressão).
- `docs/marina/kit.js`: `confirmarEstrutura`, `revisarTodas`, `exameConfirmado`, `textoImpressao`, `IMPRESSAO`.
- `src/Econcenter.Dados/Impressao/PdfLaudo.cs`.

## Faça
1. "Marcar como revisada" por estrutura; perde a marca se a estrutura mudar; "desmarcar".
2. **Confirmar exame** bloqueado enquanto houver sugestão pendente; registra `finalizar`; "Reabrir" registra `reabrir`.
   A Marina nunca confirma sozinha: por voz ela pergunta e a Doutora diz "sim".
3. Cartão Imprimir: só depois de confirmado; impressoras da rede (sem IP); estados em `laudo_impressoes`
   (preparado/solicitado/enviado/concluído/falhou); nunca dizer "impresso" quando só foi enviado.
4. Conferir que o PDF não tem números, amarelo, nem nada da Marina.

## Ao terminar
1. `dotnet build Econcenter.sln` e `dotnet test` verdes; `node docs/marina/testes/especificacao.js` continua 322 de 322
   (mais `cenarios.js`, `aprendizado.js`, `eco.js` se mexeu no `kit.js`/`motor.js`).
2. Commit com mensagem em português começando por `Marina P06: …` e `git push`.
3. Atualize `docs/plano/STATUS.md`: situação **pronta**, data, hash do commit e as **notas para a próxima parte**.
4. Feche a sessão. A próxima começa com `/proxima-parte`.
