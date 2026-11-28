# Tarefa aprovada pela cliente em 26/11/2026 — executar no Claude Code

**Leia antes:** `CLAUDE.md`, a skill `econcenter-regras`, `docs/ROADMAP.md`, `docs/proposta-laudo-estruturado/LEIA-ME.md`
e as telas em `docs/prototipo/` (principalmente Exames, Laudo, LaudoPagina1, Impressao, Financeiro, Configuracoes,
Pacientes, Paciente, Medicos, Agenda). O protótipo é a referência de layout e comportamento — abra o `.dc.html`
correspondente antes de mexer em cada tela.

**Como trabalhar:** em etapas. Ao fim de cada parte: `dotnet build`, `dotnet test` (unidade + integração no
PostgreSQL local, **porta 5433**), commit com mensagem clara e `git push`. Se algo falhar, corrija antes de seguir.
Não pule nem desligue testes. Regras invioláveis da skill continuam valendo (nada se apaga no banco, IDs a partir
de 0, códigos PREFIXO-000000, trava otimista, sem IP na tela).

---

## Parte 0 — Preparação
1. `git pull` e `git status` (o repositório deve estar limpo; se houver mudanças locais, faça commit antes).
2. `dotnet build` e `dotnet test` para confirmar que a Fase 1 está verde antes de começar.
3. Apague `docs/prototipo/LaudoPagina2.dc.html` (`git rm`): a página de imagens saiu do sistema.

## Parte A — Mudanças aprovadas (banco + ajustes da Fase 1)

### A1. Banco de dados
- Mova `docs/proposta-laudo-estruturado/V004__laudo_estruturado_financeiro.sql` e `V005__modelos_da_medica.sql`
  para `database/migrations/` **sem alterar o conteúdo** (testadas sobre V001–V003 em PostgreSQL 16).
  - V004: modelos por exame (`exame_modelos`), catálogo `estruturas`, palavras-chave `estrutura_frases`,
    vínculo de palavra-chave entre estruturas (`estrutura_frase_vinculos` + `vw_frases_da_estrutura`),
    `modelo_linhas`, `conclusoes_modelo`, `laudo_linhas` (posição, tipo, campos, valores, `impressa`, `removida`),
    `laudo_estruturas` (+ `impressa`, `adicional`, `removida`), `laudo_versoes` imutável, `vw_laudos_anteriores`,
    receita (`vw_receita_itens`, `vw_receita_por_dia`, `vw_receita_por_exame`, `receita_resumo`,
    `receita_por_exame`), despesas (`situacao` PAGO/EM ABERTO + trigger), `fin_nf` inativa, imagens/NFS-e
    desligadas em `configuracoes`.
  - V005: dados da médica — 531 palavras-chave, 211 conclusões, 43 modelos (17 exames + 10 novos com preço 0),
    575 linhas (33 marcadas `revisar`).
- `BancoEconcenter.VersaoEsperada = 5`; ajuste o teste que confere as migrações embutidas.
- `database/papeis_e_permissoes.sql`: acrescente `REVOKE UPDATE ON econ.laudo_versoes FROM econcenter_app;`
- Mova `parse.py` e `gerar_v005.py` para `tools/importar_laudos/` com um README curto (converter .doc/.docx para
  .txt com LibreOffice; `python gerar_v005.py <pasta_txt> <saida.sql>`).
- Rode o Implantador no banco local e no `econcenter_teste` (porta 5433) para aplicar V004 e V005.

### A2. Nota fiscal fora do sistema (a clínica emite manualmente)
- `Permissoes.cs`: tirar `FinNotaFiscal` do uso; a tela de Perfis lista só permissões com `ativo = true`.
- Textos: `fin_ver` = "Ver relatório (receita e atendimentos)", `cfg_ass` = "Assinatura digital".
- Tirar qualquer menção/aba de nota fiscal do app e do Financeiro.

### A3. Imagens fora do sistema (impressas direto pelo aparelho)
- Remover a aba **Configurações → Imagens** criada na Fase 1 e qualquer opção de vídeo/imagens do laudo.
- Tabela `imagens` continua no banco (não apagar); `configuracoes.imagens.habilitadas = false`.
- Textos que falavam de "pasta de imagens" passam a "pasta dos laudos (PDF)".

### A4. Tela de Exames (substitui o que a Fase 1 fez) — `docs/prototipo/Exames.dc.html`
A tela tem **três abas**: "Exames e modelos", "Estruturas e palavras-chave", "Conclusões".

**Exames e modelos**
- Lista com busca, "Mostrar desativados", preço ("a definir" + aviso para os 10 exames novos da V005),
  e as **etiquetas dos modelos** (★ = padrão) — clicar numa etiqueta abre o exame já naquele modelo.
- **Editar abre em pop-up** por cima da lista (nunca abre sozinho ao entrar na tela). Salvar/Cancelar no topo.
- Pop-up: dados (nome, duração, preço, preparo + prévia do WhatsApp; sem campo de custo) e os modelos:
  - **Abas com todos os modelos** (nome, nº de estruturas e linhas); "+ Modelo em branco", "+ Cópia do modelo
    aberto" (entra ao lado), renomear, mover ← →, "★ Usar como padrão", "Desativar modelo" (não no padrão).
  - Título impresso, técnica, conclusão normal, rodapé.
  - Estruturas: reordenar ↑ ↓, desativar, "editar no catálogo", **"+ Palavra-chave"** (busca em
    `vw_frases_da_estrutura`; entra como linha opcional), **"+ Linha nova"**, "Adicionar estrutura ao modelo"
    (do catálogo). Estrutura recém-adicionada: aviso com **Desfazer** e botão **"Remover (adicionada agora)"**;
    depois de salva, só Desativar.
  - Linhas: ↑ ↓, Editar, "Tornar opcional / fixa" (`impressa_padrao`), Desativar, aviso `revisar` (tem "a/b/c").
  - Editor de linha: textarea + **"+ Inserir campo onde está o cursor"** (número com unidade / texto curto /
    escolha com opções separadas por ;) → `{cN}` no texto + `campos` jsonb; lista de campos com "tirar";
    "Guardar também nas palavras-chave"; **"Concluir"** e **"Cancelar (descartar linha)"** para linha nova ou
    **"Cancelar alterações"** para linha existente (volta texto e campos). Linha vazia é descartada.
    Não deixa salvar o exame com linha em edição.

**Estruturas e palavras-chave**
- Lista de estruturas: buscar, criar, desativar/ativar, mostrar desativadas, contagem de palavras-chave e de
  exames que usam. Renomear muda em todos os exames.
- Palavras-chave agrupadas: **Nova / Editar / Remover** (= `ativo=false`, com Desfazer e "Mostrar removidas"
  para restaurar). Editor: rótulo, grupo, texto com campos no cursor, conclusão sugerida.
- **"Vincular de outra estrutura"**: a frase não é copiada (editar muda em todas); "Desvincular" = `ativo=false`
  no vínculo. Mostrar "VINCULADA · vem de X" e "TAMBÉM EM X".

**Conclusões** (`conclusoes_modelo`)
- Buscar, filtrar (todas / só as gerais / por exame), "Mostrar removidas", ordem ↑ ↓.
- **Nova / Editar / Remover** (= `ativo=false`, com Desfazer e Restaurar); campos no cursor; "Serve para" =
  todos os exames ou um exame (`exame_id`); máx. 600 caracteres; não deixa duplicar texto igual; normaliza ao
  salvar (maiúscula, ponto final). Editar não altera laudos prontos (eles guardam o texto em `laudo_versoes`).

**Integração Exames → Laudo (pedido da cliente)**
- Tudo o que é salvo em Exames vale na hora no Laudo: o seletor "Modelo do laudo" lista os modelos ativos do
  exame (padrão primeiro, depois `ordem`); linhas opcionais vêm desmarcadas; "+ Palavra-chave" e a busca de
  conclusões usam as listas atuais (conclusões gerais + as daquele exame). Outro computador com o laudo aberto
  recebe NOTIFY e recarrega. Rascunho cujo modelo foi desativado continua com o que tinha.
- Teste de integração: criar modelo em Exames → aparece no seletor do Laudo.

### A5. Núcleo do laudo em `Econcenter.Core` (usado na Fase 3, já com testes)
- `CampoLaudo` (chave, rotulo, tipo numero|texto|escolha, unidade, opcoes, padrao, vn) ↔ jsonb.
- `TextoLaudo.Preencher` (troca `{cN}`; vazio = `____`), `ContarVazios`, `InserirCampo(texto, cursor, campo)`
  (próximo `cN` livre; acrescenta a unidade depois se faltar), `Normalizar` (ver A7).
- `MontadorLaudo`: título, técnica, considerações do início, estruturas e linhas impressas (desligadas e
  removidas não saem), considerações antes da conclusão, CONCLUSÃO, rodapé.
- `EstimadorPagina`: área útil A4 do laudo, 2 colunas quando houver mais de 3 estruturas → % e nº de páginas.
- Testes: linha/estrutura desligada não imprime; removida não aparece; escolha usa o padrão; consideração no
  meio de uma estrutura sai no lugar certo; texto longo é quebrado; estimativa do Abdome total padrão ≈ 1 página.

### A6. Financeiro (dados agora; tela completa na Fase 4) — `docs/prototipo/Financeiro.dc.html`
- Repositório: `receita_resumo(de, ate)`, `receita_por_exame(de, ate)`, `vw_receita_por_dia`, `vw_receita_itens`
  (relatório detalhado do dia). Padrão = mês atual. Cancelado/faltou não contam. Só receita e quantidade de
  atendimentos/exames — sem custo, lucro ou margem.
- Despesas: `situacao` PAGO / EM ABERTO (trigger preenche/limpa `pago_em`), editar, "excluir" = `ativo=false`
  com restaurar. Testes de integração.

### A7. Formatação e limite de página do laudo (pedido da cliente)
- Texto digitado (linha nova, consideração, conclusão) é normalizado ao imprimir/guardar: espaços duplicados
  removidos, primeira letra maiúscula, ponto final se faltar; mesma fonte/tamanho/espaçamento das frases do modelo.
- Palavras muito longas são quebradas (espaço a cada 40 caracteres sem espaço); na tela, `overflow-wrap:anywhere`.
  Nada sai da margem da folha nem da tela.
- Considerações e linhas digitadas: máx. 600 caracteres, com contador "N de 600".
- Tela de laudo mostra "Espaço na folha" (% e páginas) e avisa quando passar de 1 página.
- PDF (QuestPDF, Fase 3): margens fixas; nenhuma frase cortada entre páginas; título de estrutura nunca sozinho
  no pé da página; "CONCLUSÃO" nunca separada do texto; da página 2 em diante cabeçalho curto (paciente, exame,
  "Continuação") e "Página X de Y"; quebra por caractere quando a palavra não cabe na coluna.

### A8. Laudo impresso — `docs/prototipo/LaudoPagina1.dc.html`
- Registrar no ROADMAP (Fase 3) o visual aprovado: faixa fina na cor da clínica, logo (ou inicial), título do
  exame grande sem caixa alta + etiqueta "ULTRASSONOGRAFIA" + técnica, quadro de dados do paciente, estruturas
  com título pequeno na cor da clínica (2 colunas se > 3), conclusão em destaque com barra lateral, rodapé com
  código e página. Sem página de imagens.

### A9. Médicos
- Botão WhatsApp embaixo do telefone (não pode sumir atrás do painel lateral); ações da linha empilhadas.

### A10. Documentação
- Skill `econcenter-regras`: sem NFS-e (emitida manualmente); sem imagens; laudo estruturado (modelos,
  palavras-chave e vínculos, conclusões, campos `{cN}`, linhas opcionais/desligadas/removidas, considerações,
  normalização e limite de página, `laudo_versoes` para comparação); Exames → Laudo em tempo real; financeiro só
  receita e atendimentos com filtro de/até; despesas PAGO/EM ABERTO.
- `docs/ROADMAP.md`: Fase 3 sem imagens e com laudo estruturado; Fase 4 sem NFS-e; registrar o que foi feito.
- Mova `docs/proposta-laudo-estruturado/` para `docs/historico/2026-11-26-laudo-estruturado/`.

### A11. Commit e push
`git commit -m "Mudanças aprovadas: laudo estruturado, exames com modelos/palavras-chave/conclusões, financeiro por período, despesas, sem NF e sem imagens"` + `git push`.

---

## Parte B — Fase 2 (Agenda e pacientes) — `docs/prototipo/Agenda.dc.html`, `Pacientes.dc.html`, `Paciente.dc.html`, `Medicos.dc.html`, `Main.dc.html`
- **Agenda** (dia/semana): slots de 20 min só como estimativa (nunca bloqueia), vários pacientes no mesmo
  horário ("+ Marcar mais alguém às HH:MM"), "+ Urgência" (cartão em destaque), fins de semana, exame avulso
  ("+ Outro exame (digitar)"), lápis edita, lixeira com confirmação na linha → status Cancelado com Desfazer,
  log de alterações, pagamento particular/convênio (carteirinha, senha), médico que encaminhou.
- **Paciente novo** cadastrado automaticamente (PAC-) na mesma transação do atendimento (grava os dois ou
  nenhum). Antes de criar, procurar parecido (mesmo telefone ou nome igual sem acento) e perguntar
  "É esta pessoa?" para não duplicar. Endereço e demais dados podem ser completados depois.
  Teste: paciente novo cria PAC e AT; telefone já cadastrado sugere o existente.
- **Pacientes**: busca por nome, código, exame e data; histórico agrupado por atendimento; clicar num exame
  mostra o **texto do laudo guardado** (sem imagens); desativar/ativar.
- **Médicos que encaminham**: cadastro, situação, contagem de pacientes encaminhados, WhatsApp visível.
- **Tempo real** entre computadores (`EscutaMudancas` / NOTIFY): agenda e listas atualizam sozinhas.
- **Início**: resumo do dia (agenda, a laudar, caixa).
- Testes de regra e de integração. Commit + push ao fim da Fase 2.

---

## Ao terminar
Atualize o ROADMAP, faça o último push e **pare**. Escreva um resumo curto: o que foi feito, o que ficou
pendente e como testar cada tela. **Não comece a Fase 3 sem aprovação da cliente.**
