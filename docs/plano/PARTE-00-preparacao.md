# Parte 00 — Preparação do ambiente

> Uma sessão do Claude Code. Comece por `docs/plano/STATUS.md` (notas da parte anterior).

## Objetivo
Deixar o ambiente pronto e verde para começar a Marina, sem mexer em nada do produto.

## Pode fazer antes da aprovação da cliente? **Sim.**

## Leia (só isto)
- `CLAUDE.md`, `docs/plano/COMECE-AQUI.md`, `docs/plano/STATUS.md`.

## Faça
> Atalho: `C:\Users\Adalberto\Projects\marina-parte-00.bat` faz os passos 1–4 e grava `marina-parte-00.log`.
> O `implantar-dev.ps1` pede a senha do postgres: só o Adalberto roda (nunca escreva a senha em arquivo).

1. `git fetch --all` e `git status` limpo (se houver mudanças locais, pergunte ao Adalberto antes de qualquer coisa).
2. Crie a branch de trabalho a partir da `fase-1-fundacao` atualizada e traga a documentação do protótipo:
   `git switch fase-1-fundacao && git pull` → `git switch -c marina/desenvolvimento` →
   `git merge --no-ff origin/marina/prototipo-aprovacao -m "Marina: traz protótipo, especificação e plano"`.
   (Se a branch já existir, só `git switch marina/desenvolvimento && git pull`.)
3. Confira o ambiente:
   - .NET 10 (`dotnet --version`), Node 18+ (`node --version`), PostgreSQL 16 na **porta 5433**.
   - `powershell -ExecutionPolicy Bypass -File tools/implantar-dev.ps1` (bancos `econcenter` e `econcenter_teste`).
   - `dotnet build Econcenter.sln` e `dotnet test` verdes; anote quantos testes passaram.
   - Última migração aplicada = **V012** (`SELECT max(versao) FROM versao_banco`).
4. Rode os testes do protótipo: `node docs/marina/testes/especificacao.js` (322), `cenarios.js` (35),
   `aprendizado.js` (5), `eco.js` (8). Todos devem passar.
5. Abra `docs/marina/abrir-marina.bat` e confira a página de teste no Edge (microfone e voz da Francisca).
6. Leia `docs/marina/AVALIACAO-TECNICA.md` (inteira) e a seção "Decisão de arquitetura" de `docs/historico/2026-12-07-marina/TAREFA.md` e anote no STATUS
   qualquer dúvida para o Adalberto.

## Não faça
- Não mova a V013 para `database/migrations` (só na Parte 01, com aprovação).
- Não altere telas nem serviços.

## Pronto quando
Branch `marina/desenvolvimento` existe no GitHub, build e todos os testes verdes, STATUS atualizado.

## Ao terminar
1. `dotnet build Econcenter.sln` e `dotnet test` verdes; `node docs/marina/testes/especificacao.js` continua 322 de 322
   (mais `cenarios.js`, `aprendizado.js`, `eco.js` se mexeu no `kit.js`/`motor.js`).
2. Commit com mensagem em português começando por `Marina P00: …` e `git push`.
3. Atualize `docs/plano/STATUS.md`: situação **pronta**, data, hash do commit e as **notas para a próxima parte**.
4. Feche a sessão. A próxima começa com `/proxima-parte`.
