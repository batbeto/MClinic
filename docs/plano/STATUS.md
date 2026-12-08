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
| 02 Repositório | pendente | | | |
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
**Parte 01 (08/12/2026, madrugada)**
- `database/migrations/V013__marina.sql` (veio do rascunho por `git mv`), atualizado com a especificação técnica:
  - `marina_propostas` com **ids estáveis**: `estrutura_id`, `linha_id`, `ref_linha_id`, `ref_estrutura_id`, `destino`
    (antes/apos/inicio/fim, nunca número) e `ordem` (jsonb); tipos novos `mover`, `trocar_pos`, `mover_estrutura`,
    `trocar_estruturas`, `ordenar_estruturas`. Os textos (`alvo_texto`…) ficam só de apoio.
  - `laudo_impressoes`: `saida` (impressora/celular/pdf), `pedido_em` (pc/celular), estados `na_fila` e `retirado`;
    **fila de impressão do PC** = `vw_fila_impressao` (qualquer usuário com `ld_enviar` imprime ou tira da fila);
    um laudo só entra uma vez na fila; sair para a impressora exige o nome dela.
  - `marina_historico` com a ação `fila_impressao`; permissão `marina_usar` (Administrador e Médica).
- `BancoEconcenter.VersaoEsperada = 13`; `Permissoes.MarinaUsar` (27 chaves); testes: `DadosTestes` (13 migrações),
  catálogo 27, `MarinaBancoTestes` (6 testes de banco).
- A V013 foi testada sobre V001–V012 em PostgreSQL 16 na nuvem: 24 de 24 verificações como `econcenter_app`.
- A fila "Laudar hoje" do celular usa a coluna que já existe: `atendimentos.ordem_fila_laudo` (V001/V007). Nada novo.
- **Próxima: Parte 02 (repositório)** — leitura/gravação das sugestões por id estável (`linha_id`), `LaudoRepositorio`.

