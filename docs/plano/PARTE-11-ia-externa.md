# Parte 11 — Modelo de IA principal + OmniRoute (§15)

> Uma sessão do Claude Code. Comece por `docs/plano/STATUS.md` (notas da parte anterior).

## Pré-requisito
**Decisão da cliente** sobre o modelo principal e quais provedores do OmniRoute podem receber dados de saúde (LGPD).
Sem isso, não comece.

## Regras
- Hoje a Marina é local (regras + rede de uma camada sobre o banco da Doutora): nada sai do computador.
- Nunca enviar nome, CPF ou código do paciente. Guardar a escolha em `configuracoes`.

## Ao terminar
1. `dotnet build Econcenter.sln` e `dotnet test` verdes; `node docs/marina/testes/especificacao.js` continua 322 de 322
   (mais `cenarios.js`, `aprendizado.js`, `eco.js` se mexeu no `kit.js`/`motor.js`).
2. Commit com mensagem em português começando por `Marina P11: …` e `git push`.
3. Atualize `docs/plano/STATUS.md`: situação **pronta**, data, hash do commit e as **notas para a próxima parte**.
4. Feche a sessão. A próxima começa com `/proxima-parte`.
