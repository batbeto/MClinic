# Parte 05b — Ordenação de frases e estruturas

> Uma sessão do Claude Code. Comece por `docs/plano/STATUS.md` (notas da parte anterior).
> **Feita em 08/12/2026** (ver STATUS: arquivos, decisões e testes).

## Pré-requisito
Parte 05 pronta. Autorização do Adalberto: **dada em 08/12/2026**.

## Reaproveite (não reescreva)
- **Biblioteca 1.1.0** `Biblioteca.Base/Dominio/Ordenacao.cs`: `Ordenacao.Mover`, `Trocar`, `Restaurar`, `OrdensQueMudaram`
  (grava só as linhas cuja `ordem` mudou, com trava otimista) e `Destino<T>` (antes/depois de outro id, começo, fim, andar N).
  Par em JS: `biblioteca/js/ordenacao.js` (`entender` = pedido falado). Referencie o projeto da biblioteca, não copie.
- **Protótipo (kit.js)**, já aprovado: `posicaoNova` (anda a partir da posição atual, para na ponta, junta pedidos repetidos),
  `moverBotao` (botões ↑ ↓ entram direto), `cmdMover`/`andarPorVoz` (voz vira sugestão), selo "↕ ✓ ✕" no lugar novo
  (sem cartão amarelo), celular: só "+" e "‹" visíveis; tocar "‹" ou arrastar para a esquerda revela Subir/Descer/Editar/Tirar.

## Leia (só isto)
- `docs/marina/ESPECIFICACAO-TECNICA.md` §11 e §12; `docs/marina/AVALIACAO-TECNICA.md` itens 10 e 11.
- `LaudoRepositorio.SalvarAsync` (como a `ordem` é gravada) e `EditorLaudo.razor`.

## Faça
1. Mover frase: muda só a `ordem` dentro da mesma `laudo_estrutura_id` (para cima, para baixo, para a posição N,
   trocar com outra). Nunca muda o `id`, o texto, os valores, o estado de aprovação nem o histórico.
2. Mover estrutura: muda a `ordem` da estrutura; as linhas vão junto (pertencem a ela). Nada é copiado.
3. Se o pedido levaria uma frase para outra estrutura, perguntar antes.
4. Pela Marina: sugestão de ordem em amarelo (confirmar/rejeitar/desfazer). Pelos botões da Doutora: direto.
5. Voz: "sobe a linha 5", "desce a linha 5", "coloca a linha 7 depois da linha 3", "troca as linhas 4 e 5",
   "sobe a estrutura 3", "troca as estruturas 2 e 3". Acrescentar ao `docs/marina/COMANDOS.md` e ao `MZ.COMANDOS`.
6. Testes: ID igual depois de mover; desfazer volta a ordem; mover estrutura leva todas as linhas e sugestões.

## Ao terminar
1. `dotnet build Econcenter.sln` e `dotnet test` verdes; `node docs/marina/testes/especificacao.js` continua passando.
2. Commit `Marina P05b: …` e `git push`.
3. Atualize `docs/plano/STATUS.md` com data, commit e notas para a próxima parte.
