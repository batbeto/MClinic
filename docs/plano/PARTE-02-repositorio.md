# Parte 02 — Repositório da Marina (.NET)

> Uma sessão do Claude Code. Comece por `docs/plano/STATUS.md` (notas da parte anterior).
> **Feita em 08/12/2026** (ver STATUS: arquivos, decisões e testes).

## Objetivo
Toda a regra de sugestões, decisões e histórico no C#, testada, sem tela ainda.

## Leia (só isto)
- `docs/marina/kit.js`, só o objeto `MZ` (do começo até `};` antes de `class MarinaAssistente`): é a especificação
  executável. Funções-chave: `aplicar`, `decidir`, `inversa`, `numerosLinhas`, `numerosSugestoes`, `assinatura`,
  `textoImpressao`, `registrar`, `marcarRevisada`.
- `src/Econcenter.Dados/Repositorios/LaudoRepositorio.cs` (como o laudo e as linhas são gravados).
- Biblioteca: `biblioteca/js/alteracoes-provisorias.js` (mesmos estados) e `biblioteca/dotnet/Biblioteca.Postgres`.

## Faça
0. **IDs estáveis (especificação técnica §12):** toda sugestão aponta para `laudo_linhas.id` / `laudo_estruturas.id`
   (+ `versao_linha`), nunca para o texto (o protótipo usa o texto só por simplicidade). O número que a Doutora fala é a
   posição na tela (pela `ordem`); traduza posição → ID no momento do comando. Mudar posição nunca muda ID.
1. `src/Econcenter.Dados/Repositorios/MarinaRepositorio.cs`:
   propor, editar (sugestão), confirmar, rejeitar, desfazer, restaurar, revisar/desmarcar estrutura,
   listar pendentes do laudo, histórico do laudo, finalizar (confirmar exame), reabrir.
2. Cada decisão numa transação: aplica em `laudo_linhas`, grava `marina_historico` com o `antes`, muda a situação
   da sugestão. **Trava otimista** pela `versao_linha` da sugestão (no protótipo: "assinatura"); versão velha →
   `ConflitoEdicaoException`.
3. Tipos de sugestão (os mesmos do `MZ.aplicar`): incluir (no fim ou depois de uma linha), trocar, tirar,
   normal (texto do modelo), incluir_estrutura (com 1ª linha opcional), tirar_estrutura, restaurar, conclusão
   (acrescentar ou trocar).
4. "Desfazer" de qualquer ação, um passo por vez (`ultimaAcao` do kit): rejeitar e confirmar devolvem a sugestão ao
   amarelo; o que a Doutora fez pelos botões só volta o laudo.
5. Testes xUnit (regra) + integração (banco): portar os casos de `docs/marina/testes/especificacao.js` das seções
   de decisão, conflito, desfazer e restaurar.

## Não faça
- Não ponha regra de decisão no JS do app: no app, o JS só pede; quem decide e grava é este repositório.

## Ao terminar
1. `dotnet build Econcenter.sln` e `dotnet test` verdes; `node docs/marina/testes/especificacao.js` continua 322 de 322
   (mais `cenarios.js`, `aprendizado.js`, `eco.js` se mexeu no `kit.js`/`motor.js`).
2. Commit com mensagem em português começando por `Marina P02: …` e `git push`.
3. Atualize `docs/plano/STATUS.md`: situação **pronta**, data, hash do commit e as **notas para a próxima parte**.
4. Feche a sessão. A próxima começa com `/proxima-parte`.
