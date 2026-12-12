# Parte 08 — Voz da Marina no app

> **Mudou em 11/12/2026 (decisão do Adalberto):** em vez da Francisca pelo Azure, a **Dora** (Kokoro-82M, voz pf_dora),
> gratuita e sem terceiros, rodando no próprio aparelho. E a Marina só lê as frases do laudo quando a Doutora pede.
> O texto original da parte (Azure) fica abaixo, só como histórico.

## Feito (12/12/2026)
- `docs/marina/voz.js` (EconVoz): texto → fonemas (léxico `voz/lexico.json`, gerado com o espeak-ng por
  `gerar_lexico_voz.py`, + regras do português para nomes), números/unidades por extenso, o modelo pelo onnxruntime-web
  e o som frase por frase (a primeira já toca enquanto as outras são geradas); falas comuns geradas antes (`COMUNS`).
- Kit: `MZ.voz` (a Dora) no lugar da voz do navegador; `MZ.calar()`/`MZ.falando()`; o que está entre “ ” (frases do laudo)
  só é falado quando a Doutora pede ("lê…", "repete", "como ficou?", "o que você mudou?"); na tela continua tudo.
- PC: `VozDora` (Desktop) baixa uma vez o modelo (92 MB) e o motor (15 MB) para `%LOCALAPPDATA%\Econcenter\voz`
  (`Core/Voz/PacoteDora`: endereços fixos + SHA-256) e entrega ao JS; até lá, a voz do Windows.
- Celular: o serviço na nuvem baixa o mesmo pacote e entrega em `/c/voz/` (só celular autorizado); o celular guarda no
  aparelho. No Wi-Fi baixa sozinho; no 4G pergunta antes ("Ativar a voz da Dora").
- Testes: `docs/marina/testes/voz.js` (18) e `VozDoraTestes.cs` (2).

---
# (histórico) Parte 08 — Voz da Francisca no app (Azure)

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
