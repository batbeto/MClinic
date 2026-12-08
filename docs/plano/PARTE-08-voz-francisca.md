# Parte 08 — Voz da Francisca no app (Azure)

> Uma sessão do Claude Code. Comece por `docs/plano/STATUS.md` (notas da parte anterior).

## Objetivo
A Marina fala sempre com a Francisca, também no app (o WebView2 não tem as vozes naturais do Edge).

## Pré-requisito
Conta do Azure AI Speech em nome da clínica (decisão do Adalberto) e a chave entregue pelo Adalberto, que você
grava cifrada. **Nunca peça nem guarde senha de ninguém.**

## Faça
1. `IVozMarina.FalarAsync(texto)` no C#, com `Microsoft.CognitiveServices.Speech` e a voz `pt-BR-FranciscaNeural`.
2. Chave e região em `CofreSegredos` (cifrado); tela em Configurações › Integrações (só administrador).
3. Sem internet ou sem chave: melhor voz feminina local do Windows, avisando uma vez. **A Thalita nunca é usada.**
4. O JS só pede para falar; "pare" cancela a fala no C# também.

## Ao terminar
1. `dotnet build Econcenter.sln` e `dotnet test` verdes; `node docs/marina/testes/especificacao.js` continua 322 de 322
   (mais `cenarios.js`, `aprendizado.js`, `eco.js` se mexeu no `kit.js`/`motor.js`).
2. Commit com mensagem em português começando por `Marina P08: …` e `git push`.
3. Atualize `docs/plano/STATUS.md`: situação **pronta**, data, hash do commit e as **notas para a próxima parte**.
4. Feche a sessão. A próxima começa com `/proxima-parte`.
