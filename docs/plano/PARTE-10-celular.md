# Parte 10 — Marina no celular da Doutora

> Uma sessão do Claude Code. Comece por `docs/plano/STATUS.md` (notas da parte anterior).

## Objetivo
O celular com as abas Marina / Laudo / Histórico, mandando pedidos ao PC.

## Leia (só isto)
- `docs/prototipo/Marina.dc.html` (celular) e `docs/marina/Celular.tpl.html`.
- `src/Econcenter.Nuvem/Program.cs` (o serviço na nuvem já existe para o link do paciente).

## Faça
1. Página servida pelo `Econcenter.Nuvem` (HTTPS) só para celulares autorizados (`celulares`, token guardado só com hash).
2. O celular **não aplica** decisões: manda pedido; o PC aplica; conflito volta como aviso.
3. Aba Laudo com a mesma visão do PC, os botões `+ ✎ ×` e as caixas de valor.
4. **Imprimir no celular = o mesmo PDF do `PdfLaudo`** (pedido ao servidor), só de laudo confirmado. Nunca um modelo próprio.

## Ao terminar
1. `dotnet build Econcenter.sln` e `dotnet test` verdes; `node docs/marina/testes/especificacao.js` continua 322 de 322
   (mais `cenarios.js`, `aprendizado.js`, `eco.js` se mexeu no `kit.js`/`motor.js`).
2. Commit com mensagem em português começando por `Marina P10: …` e `git push`.
3. Atualize `docs/plano/STATUS.md`: situação **pronta**, data, hash do commit e as **notas para a próxima parte**.
4. Feche a sessão. A próxima começa com `/proxima-parte`.

## Já aprovado no protótipo (08/12) — reproduzir igual
- Fila de pacientes igual à do PC: posição, "chegou HH:MM", "Laudo · N de M exames prontos", "Mudar a ordem ‹ ›".
  A ordem é uma só para todos os aparelhos (no protótipo `econ.fila`; no app, a mesma coluna/tabela da fila do PC).
- Linha do laudo no celular: só "+" e "‹" visíveis; "‹" ou arrastar para a esquerda revela Subir/Descer/Editar/Tirar.
- Botões da Doutora no celular entram direto (como no PC); a Marina continua sugerindo em amarelo.
- Impressão (só depois de confirmado): "Imprimir no PC" põe o laudo na **fila de impressão do PC** (qualquer usuário com a
  permissão de imprimir laudos imprime ou tira da fila); "Imprimir no celular" e "PDF" usam o MESMO `PdfLaudo` do PC
  (mesmas regras: A4, cabeçalho, "Continuação", 2 colunas, sem cortar frase), baixado do servidor. Também por voz.
