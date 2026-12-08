# Plano de desenvolvimento da Marina — comece aqui

> Preparado em 07/12/2026 à noite. O desenvolvimento está quebrado em **partes pequenas**, uma por sessão do
> Claude Code, para o contexto não se perder. Cada parte tem um arquivo próprio com tudo o que precisa.

## Como trabalhar (todo dia)
1. Abra o Claude Code na pasta `C:\Users\Adalberto\Projects\econcenter`.
2. Digite **`/proxima-parte`** (o `enviar-marina-para-github.bat` instala esse comando em `.claude\commands`; se o
   Claude Code não reconhecer, copie `docs\plano\comandos-claude\*.md` para `.claude\commands\`). O Claude lê o `STATUS.md`, pega a próxima parte pendente, lê **só** o arquivo
   dela (e os arquivos que ela manda ler), faz, testa, faz o commit e atualiza o `STATUS.md`.
3. **Uma parte por sessão.** Terminou a parte? Feche a sessão (ou `/clear`) e comece a próxima com `/proxima-parte`.
   Se a sessão ficar longa no meio de uma parte, peça "anota onde paramos no STATUS.md" antes de fechar.
4. O `STATUS.md` é a memória entre as sessões: o que foi feito, o commit, e as **notas para a próxima parte**.

## Antes de tudo: aprovação
- A Marina só entra no app **depois que a Dra. Creuzelina aprovar o protótipo** (Fase 3 só com aprovação;
  a migração V013 não vai para `database/migrations` antes disso).
- Sem aprovação, só a **Parte 00** (preparar o ambiente) pode ser feita.
- Quando aprovar: anote a data no `STATUS.md` (campo "Aprovação da cliente") e no `docs/ROADMAP.md`.

## Ordem das partes
| Parte | Arquivo | Resumo | Precisa de |
|---|---|---|---|
| 00 | `PARTE-00-preparacao.md` | Ambiente, branch, testes verdes | — |
| 01 | `PARTE-01-banco.md` | Migração V013 + testes de banco | aprovação |
| 02 | `PARTE-02-repositorio.md` | `MarinaRepositorio`: sugestões, decisões, histórico, trava otimista | 01 |
| 03 | `PARTE-03-ponte-webview.md` | motor.js/kit.js no WebView2 + ponte `MZ` ↔ C# + microfone | 02 |
| 04 | `PARTE-04-laudo-sugestoes.md` | Tela Laudos: números, cartões amarelos, confirmar/rejeitar/editar | 03 |
| 05 | `PARTE-05-laudo-botoes-pesquisa.md` | Botões + ✎ ×, pesquisa manual, conclusão, desfazer | 04 |
| 05b | `PARTE-05b-ordenacao.md` | Mover/trocar frases e estruturas (ID estável × posição) | 05 + autorização |
| 06 | `PARTE-06-revisao-confirmar-imprimir.md` | Revisão, Confirmar exame, impressão | 05 |
| 07 | `PARTE-07-marina-canto-e-voz.md` | Marina em miniatura no canto + comandos de voz | 06 |
| 08 | `PARTE-08-voz-francisca.md` | Voz da Francisca (Azure) | 07 + conta Azure |
| 09 | `PARTE-09-tempo-real.md` | Vários computadores ao mesmo tempo, conflitos | 07 |
| 10 | `PARTE-10-celular.md` | Marina no celular da Dra. | 09 |
| 11 | `PARTE-11-ia-externa.md` | Modelo de IA + OmniRoute (§15) | decisão da cliente |
| 12 | `PARTE-12-entrega.md` | Testes finais, treinamento, roadmap | todas |

## Especificação técnica e avaliação (08/12)
- `docs/marina/ESPECIFICACAO-TECNICA.md` (recebida em 08/12, em inglês) e **`docs/marina/AVALIACAO-TECNICA.md`**
  (o que já existe no app, o que reaproveitar, o que falta e os ajustes deste plano). Leia a avaliação na Parte 00.
- Regra da especificação: **não mudar nada já validado do app sem autorização**. As partes que mexem em estrutura
  (02 com IDs estáveis, 05b ordenação) esperam a autorização do Adalberto anotada no STATUS.

## Referências (não precisa ler tudo; cada parte diz o que ler)
- Regras do projeto: `CLAUDE.md` e a skill `econcenter-regras`.
- Biblioteca central: `C:\Users\Adalberto\Projects\biblioteca\README.md` (consultar antes de criar qualquer peça).
- Especificação da cliente: `docs/marina/ESPECIFICACAO.md`.
- Comandos de voz: `docs/marina/COMANDOS.md` (o mesmo catálogo está em `MZ.COMANDOS`, no `kit.js`).
- Protótipo (referência de comportamento): `docs/prototipo/Laudo.dc.html`, `docs/prototipo/Marina.dc.html` e a página
  de teste `docs/marina/Marina-teste-de-voz.html` (abrir com `docs/marina/abrir-marina.bat`).
- Testes do protótipo: `node docs/marina/testes/especificacao.js` (322 de 322) + `cenarios.js`, `aprendizado.js`, `eco.js`.
- Tarefa completa (visão geral, já quebrada aqui): `docs/historico/2026-12-07-marina/TAREFA.md`.

## Regras que valem em todas as partes
- Nada se apaga (sem DELETE/TRUNCATE; "excluir" é desativar). IDs a partir de 0. Códigos PREFIXO-000000.
- Trava otimista em todo UPDATE de tela (`versao_linha`). Sem `ON CONFLICT`. Sem IP na tela.
- **Toda mudança da Marina é provisória (amarelo) até a Doutora confirmar.** O que a Doutora faz com os botões entra direto.
- A Marina **não lê nada sozinha** e **só escreve texto livre quando a Doutora pede** ("escreve …").
- Segredos (chave do Azure, tokens) só cifrados (`CofreSegredos`), nunca em texto.
- PostgreSQL de desenvolvimento na **porta 5433**.
- Ao fim de cada parte: `dotnet build`, `dotnet test`, `node docs/marina/testes/especificacao.js`, commit, push.
