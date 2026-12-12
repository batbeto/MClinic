# Parte 05 — Tela Laudos: botões + ✎ ×, pesquisa manual, conclusão

> Uma sessão do Claude Code. Comece por `docs/plano/STATUS.md` (notas da parte anterior).
> **Feita em 08/12/2026** (ver STATUS: arquivos, decisões e testes).

## Objetivo
A Doutora mexe no laudo sozinha, sem falar com a Marina, com a mesma pesquisa da tela Laudos.

## Leia (só isto)
- `docs/marina/kit.js`: `editarManual`, `buscaManual`, `usarDoBanco`, `padroes` e o trecho `dadosLaudo` de `sugs`.
- `docs/prototipo/Laudo.dc.html` (botões `+ ✎ ×`, caixa de edição com pesquisa, conclusão).
- Componentes existentes de pesquisa: "+ Palavra-chave" e a busca de conclusões em `EditorLaudo.razor`.
  **Reaproveite esses componentes**; não crie uma segunda pesquisa.

## Faça
1. `+` no topo (estrutura no começo), `+` e `+ Estrutura` no cabeçalho de cada estrutura, `+ ✎ ×` em cada linha.
2. Caixa de edição com a **pesquisa no banco** (frases da estrutura, todas com a busca vazia; mostra "sugere na
   conclusão"). Escolher põe a frase com os campos de valor.
3. Conclusão com `+` (acrescentar) e `✎` (editar), pesquisa de conclusões do exame a partir de 2 letras e
   "Sugestões das frases usadas".
4. **Caixas de valor** como já são na tela do PC (laranja, "—"): na visão da Marina e no celular, iguais. Valor muda só
   `valores[cN]`, nunca vira texto puro; campos vazios continuam. Voz: "mostrar os campos vazios", "linha 8, primeiro
   valor 10,5" (sugestão em amarelo; vários valores da mesma linha numa sugestão só); sem linha clara, perguntar.
5. Ação da Doutora entra **direto** (sem amarelo), grava histórico com origem `clique` e o `antes`; "desfaz" volta.

## Ao terminar
1. `dotnet build Econcenter.sln` e `dotnet test` verdes; `node docs/marina/testes/especificacao.js` continua 322 de 322
   (mais `cenarios.js`, `aprendizado.js`, `eco.js` se mexeu no `kit.js`/`motor.js`).
2. Commit com mensagem em português começando por `Marina P05: …` e `git push`.
3. Atualize `docs/plano/STATUS.md`: situação **pronta**, data, hash do commit e as **notas para a próxima parte**.
4. Feche a sessão. A próxima começa com `/proxima-parte`.
