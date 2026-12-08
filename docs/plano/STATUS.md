# Status do desenvolvimento da Marina

> Atualize este arquivo **ao fim de cada parte** (e antes de fechar uma sessão no meio de uma parte).
> É a memória entre as sessões do Claude Code.

- **Aprovação da cliente / liberação da Parte 01:** Adalberto mandou começar a Parte 01 em 08/12/2026 03:32 ("comece parte 01").
- **Branch de desenvolvimento:** `marina/desenvolvimento` (criada na Parte 00)
- **Protótipo de referência:** branch `marina/prototipo-aprovacao`, versão de 08/12/2026 (322 testes)
- **Especificação técnica:** `docs/marina/ESPECIFICACAO-TECNICA.md` · avaliação: `docs/marina/AVALIACAO-TECNICA.md`
- **Autorização para mudanças estruturais** (IDs estáveis na Parte 02, ordenação na 05b): **dada pelo Adalberto em 08/12/2026** ("gostei de tudo… comece o desenvolvimento").
- **Decisões pendentes:** conta do Azure para a voz da Francisca (Parte 08); §15 modelo de IA + OmniRoute (Parte 11);
  candidatos da biblioteca (`biblioteca/CANDIDATOS.md`, itens 1–15)

| Parte | Situação | Data | Commit | Observação |
|---|---|---|---|---|
| 00 Preparação | **pronta** | 08/12/2026 | ver `git log` (Marina P00) | build ok, 191 testes do app, protótipo 322/35/5/8 |
| 01 Banco V013 | **pronta** | 08/12/2026 | ver `git log` (Marina P01) | V013 em database/migrations; versão 13 |
| 02 Repositório | **pronta** | 08/12/2026 | ver `git log` (Marina P02) | MarinaRepositorio + AplicadorMarina; 28 testes novos/da Marina |
| 03 Ponte WebView2 | pendente | | | |
| 04 Laudo: sugestões | pendente | | | |
| 05 Laudo: botões e pesquisa | pendente | | | |
| 05b Ordenação | pendente (autorizada) | | | protótipo e biblioteca prontos |
| 06 Revisão, confirmar, imprimir | pendente | | | |
| 07 Marina no canto + voz | pendente | | | |
| 08 Voz Francisca (Azure) | aguardando conta Azure | | | |
| 09 Tempo real | pendente | | | |
| 10 Celular | pendente | | | |
| 11 IA externa (§15) | aguardando decisão | | | |
| 12 Entrega | pendente | | | |

## Notas para a próxima parte
**Parte 02 (08/12/2026)**
- `src/Econcenter.Dados/Marina/`:
  - `PropostaMarina.cs`: `PropostaMarina` (ids estáveis: `EstruturaId`, `LinhaId`, `RefLinhaId`, `RefEstruturaId`, `Destino`, `Ordem`),
    `LinhaNova` (texto + campos + valores, JSON igual ao protótipo), `TipoProposta`, `SituacaoProposta`, `QuemPediu`, `PassoMarina`.
  - `AplicadorMarina.cs`: aplica cada tipo no `LaudoEdicao` em memória (sem banco); `PosicoesLaudo` traduz o número da tela → id.
    Mudar de lugar usa `Ordenacao` da biblioteca.
  - `MarinaRepositorio.cs`: `ProporAsync`, `PendentesAsync`, `LerAsync`, `EditarAsync`, `DecidirAsync` (id → versão vista; tudo ou
    nada; `ConflitoEdicaoException`), `AplicarDiretoAsync` (botões da Doutora), `DesfazerAsync` (um passo por vez),
    `RevisarAsync`/`RevisadaAsync`, `HistoricoAsync`, `RegistrarAsync` (finalizar/reabrir/imprimir/fila), `FinalizarAsync`
    (só sem amarelo), `ReabrirAsync`, `Resumo`.
- Decisão = mesma transação: lê o laudo (`LaudoRepositorio.LerAsync`, agora `internal`), aplica, grava
  (`LaudoRepositorio.GravarAsync`, agora `internal`, trava otimista do laudo), guarda no histórico a **foto de antes**
  (linhas e estruturas pelo id, inclusive tiradas) e tira a marca de revisada da estrutura que mudou.
- Desfazer: volta a foto (nada se apaga, então volta exato). Confirmar/rejeitar da Marina → cópia pendente (o banco não deixa
  a decidida voltar); botão da Doutora → só o laudo. "propor" ainda pendente → sugestão `desfeita`.
- `lib/Biblioteca.Base` = cópia da biblioteca 1.1.0 (o repositório compila sozinho). Atualizar: ver `lib/Biblioteca.Base/VERSAO.txt`.
- Testes: `MarinaAplicadorTestes` (11, sem banco), `MarinaRepositorioTestes` (11, banco), `LaudoDeTeste` (ajudante comum, usado
  também por `MarinaBancoTestes`). Rodados antes num PostgreSQL 16 com V001–V013: 28 de 28.
- **Próxima: Parte 03 (ponte WebView)** — o JS da Marina (kit) chama o `MarinaRepositorio` pelo app; o JS só pede, quem decide é o C#.

