# Parte 09 — Vários computadores ao mesmo tempo

> Uma sessão do Claude Code. Comece por `docs/plano/STATUS.md` (notas da parte anterior).

## Objetivo
PC da sala de laudos, recepção e celular vendo as mesmas sugestões, sem uma decisão atropelar a outra.

## Leia (só isto)
- `src/Econcenter.Dados/EscutaMudancas.cs`, `src/Econcenter.Desktop/Servicos/TempoReal.cs`.
- `docs/marina/kit.js`: `processarPedidos`, `decidirGuardado`, aviso de conflito (`econ.marina.aviso`).

## Faça
1. Ao chegar NOTIFY de `marina_propostas`/`marina_historico` do laudo aberto, recarregar as sugestões.
2. Conflito (a sugestão mudou antes da decisão) → aviso "Esta sugestão foi alterada em outro computador".
3. Trava "em edição" do laudo continua valendo.

## Ao terminar
1. `dotnet build Econcenter.sln` e `dotnet test` verdes; `node docs/marina/testes/especificacao.js` continua 322 de 322
   (mais `cenarios.js`, `aprendizado.js`, `eco.js` se mexeu no `kit.js`/`motor.js`).
2. Commit com mensagem em português começando por `Marina P09: …` e `git push`.
3. Atualize `docs/plano/STATUS.md`: situação **pronta**, data, hash do commit e as **notas para a próxima parte**.
4. Feche a sessão. A próxima começa com `/proxima-parte`.

## Feito (09/12/2026)
- Laudos ouve `marina_historico` e `laudo_impressoes` também; recarrega sozinha (sem perder o que a Doutora digita).
- Aviso padrão de conflito "Esta sugestão foi alterada em outro computador." (C#, ponte e kit).
- Testes: `MarinaTempoRealTestes` (2), `especificacao.js` confere o aviso ao celular.
