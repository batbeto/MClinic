# Parte 01 — Banco: migração V013

> Uma sessão do Claude Code. Comece por `docs/plano/STATUS.md` (notas da parte anterior).

## Objetivo
Criar as tabelas da Marina no banco.

## Pré-requisito
Liberada pelo Adalberto em 08/12/2026 (anotado no STATUS). **Feita em 08/12/2026.**

## Leia (só isto)
- `docs/marina/V013__marina.rascunho.sql` (já testado sobre V001–V012 em PostgreSQL 16).
- `src/Econcenter.Dados/BancoEconcenter.cs` (constante `VersaoEsperada`) e o teste das migrações embutidas.
- Regras 1–8 de dados na skill `econcenter-regras`.

## Faça
1. `git mv docs/marina/V013__marina.rascunho.sql database/migrations/V013__marina.sql` e confira o cabeçalho.
2. Confira que o script repete o bloco `DO $$` de triggers do V001 para as tabelas novas e termina com
   `INSERT INTO versao_banco`.
3. `BancoEconcenter.VersaoEsperada = 13`; ajuste o teste de migrações embutidas.
4. Testes de integração (banco `econcenter_teste`, porta 5433):
   - sugestão decidida não muda mais; `marina_historico` não aceita UPDATE nem DELETE;
   - `laudo_impressoes` bloqueia impressão com laudo em rascunho;
   - DELETE bloqueado em todas as tabelas novas; IDs começam em 0.
5. Rode o Implantador contra o banco de desenvolvimento e confira a versão 13.

## Tabelas (resumo)
`celulares`, `marina_propostas` (pendente/confirmada/rejeitada/desfeita + editada), `marina_historico` (imutável,
com `antes`), `laudo_estruturas.revisada_em/por`, `laudo_impressoes`, `marina_apelidos`, `marina_frase_usos`,
permissão `marina_usar`.

## Ao terminar
1. `dotnet build Econcenter.sln` e `dotnet test` verdes; `node docs/marina/testes/especificacao.js` continua 322 de 322
   (mais `cenarios.js`, `aprendizado.js`, `eco.js` se mexeu no `kit.js`/`motor.js`).
2. Commit com mensagem em português começando por `Marina P01: …` e `git push`.
3. Atualize `docs/plano/STATUS.md`: situação **pronta**, data, hash do commit e as **notas para a próxima parte**.
4. Feche a sessão. A próxima começa com `/proxima-parte`.
