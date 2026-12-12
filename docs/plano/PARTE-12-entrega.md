# Parte 12 — Testes finais, treinamento e entrega

> Uma sessão do Claude Code. Comece por `docs/plano/STATUS.md` (notas da parte anterior).

## Faça
1. Portar `docs/marina/testes/*.js` para rodar no CI (Node) junto com `dotnet test`.
2. Atualizar `docs/treinamento/GUIA-RAPIDO.md` com os comandos de voz (a partir do `COMANDOS.md`).
3. Atualizar `docs/ROADMAP.md` (Marina pronta) e o instalador, se algo novo precisar ir junto.
4. Teste na clínica com a Doutora; anote ajustes como novas partes no STATUS.

## Feito (12/12/2026)
- CI pronto (`tools/ci/testes.yml`; para ativar, copie para `.github/workflows/`), guia rápido, roteiro e documentação da nuvem atualizados.
- Item 4 (teste na clínica com a Doutora) fica para a visita: anotar os ajustes como novas partes no STATUS.

## Ao terminar
1. `dotnet build Econcenter.sln` e `dotnet test` verdes; `node docs/marina/testes/especificacao.js` continua 322 de 322
   (mais `cenarios.js`, `aprendizado.js`, `eco.js` se mexeu no `kit.js`/`motor.js`).
2. Commit com mensagem em português começando por `Marina P12: …` e `git push`.
3. Atualize `docs/plano/STATUS.md`: situação **pronta**, data, hash do commit e as **notas para a próxima parte**.
4. Feche a sessão. A próxima começa com `/proxima-parte`.
