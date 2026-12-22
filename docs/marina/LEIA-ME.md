# Marina — assistente de voz da Dra. (PROTÓTIPO para aprovação, 05/12/2026)

> Protótipo descartável. Ainda não é código do app.
> Depois de aprovado, vira `Core/Marina` (C#), as telas Blazor, o app do celular e a migração V013.

## Como funciona (decisões da cliente)
1. **Onde fica:** só no **celular** da Dra. O programa do computador não tem Marina (decisão de 22/12/2026); o que ela sugere pelo celular aparece em amarelo na tela Laudos. O que este documento diz sobre o "canto" no PC ficou como histórico.
2. **Laudo como branch:**
   - Tudo o que a Marina muda vira **sugestão amarela**, com ✓ Confirmar, Editar e ↶ Desfazer.
   - O laudo de verdade só muda quando a Dra. **confirma no PC**. Antes disso é provisório.
   - No topo há "Confirmar todas" e "Desfazer todas".
3. **Celular → PC na hora:**
   - O que a Dra. fala no celular aparece **imediatamente** no laudo aberto no PC, em amarelo, marcado "pelo celular".
   - No banco, a sugestão é gravada em `marina_propostas` com situação `pendente`. O aviso `econ_mudancas` atualiza o PC.
   - Ao confirmar, o app grava em `laudo_linhas` e marca `confirmada`, na mesma transação.
   - **Permanente só se confirmado.** Desfazer = `descartada`. Nada é apagado.
4. **Aprende com a Dra.:**
   - `aprende: fígado com calcificação puntiforme de 0,3 cm` → vira frase da Dra. Os números viram campos.
     A estrutura (Fígado) e a palavra-chave são escolhidas pelo vocabulário das frases dela e pelo exame aberto.
   - `aprende conclusão: …` → conclusão nova para o exame.
   - `quando eu disser fígado brilhante é esteatose leve` → apelido.
   - Texto ditado com `escreve …` tem o botão **"Confirmar e ensinar à Marina"**.
   - Quando a Marina não tem certeza, oferece opções. A escolha da Dra. vira aprendizado.
   - Ela também prefere as frases mais usadas pela Dra.
5. **Segurança:**
   - A Marina só usa textos da Dra.
   - Na agenda, **sempre pede "sim"** antes de mudar.
   - No modo mãos livres, só obedece frases que começam com "Marina".
   - Não aceita sugestão em laudo assinado.

## Jeito da Marina (aprovado em 05/12)
- **Rosto:** robozinho original, com olhos turquesa que mudam conforme o momento: feliz (parada), olhos abertos com anel pulsando (ouvindo), pontinhos (procurando) e boquinha mexendo (falando). Desenho em `rosto.py`.
- **Assume a tela quando chamada:** botão com o rostinho no PC, "Chamar a Marina" no celular, ou a palavra "Marina".
  - Ela fica em primeiro plano ouvindo, e o app continua funcionando atrás.
  - Para dispensar: "obrigada, Marina" → "Por nada, Doutora!".
- **Cordial:**
  - Ao ser chamada: "Boa tarde, Doutora! Estou ouvindo." ou "Sim, Doutora?".
  - Responde ao cumprimento da Dra. com o mesmo cumprimento.
  - Ao terminar: "Pronto, Doutora. Pedi para … Está esperando a sua aprovação no PC."
- **Quando não tem certeza:**
  - Busca no banco da Dra., lê a frase mais parecida e pergunta "É essa?".
  - A Dra. responde "sim", "a próxima", "a segunda" ou "nenhuma".
  - Se acabar a lista, ela pede para dizer de outro jeito ou ditar com "escreve".
  - "procura frases de vesícula" lê três opções.
- **Escolher por voz:** "abre a Maria", "abre o José", "abrir tireoide", "próximo exame", "exame anterior", "próximo paciente".
  - Se o atendimento não começou, ela pergunta se pode começar.
  - O PC acompanha o que foi escolhido no celular (`econ.marina.foco`; no app, pelo aviso do banco).
- **Celular:** mãos livres e respostas em voz alta **sempre ligados** na primeira tela. A caixa de texto fica na tela da Marina.

## Atualização de 05/12 (noite): mais humana
- **Tela cheia com efeitos.** Quando chamada, a Marina ocupa quase toda a tela, com fundo animado (aurora), rosto grande flutuando e ondas que crescem com a voz da Doutora.
  - O volume do microfone é lido em tempo real pelo navegador.
  - Enquanto ela fala, as ondas pulsam. Quando um pedido dá certo, aparecem estrelinhas.
- **Reage enquanto a Doutora fala:**
  - a frase aparece ao vivo;
  - o nome da estrutura é destacado em amarelo;
  - o paciente ou exame citado acende na lista.
- **Voz feminina:** escolhe a melhor voz feminina pt-BR do aparelho (Francisca, Thalita, Luciana, Maria, Google português…).
  - Não desliga o microfone enquanto fala: ignora o que ouvir nesse tempo, para não ouvir a si mesma.
  - Tem um vigia que religa o microfone se o navegador o derrubar.
- **Simpática e do dia a dia:**
  - "como você está", "estou cansada", "que horas são", "que dia é hoje", "qual o seu nome", "me ajuda", "muito bem", "desculpa", "repete", "fala mais devagar/baixo", "café", "conta uma piada";
  - confirmações variadas: "Prontinho, Doutora", "Feito, Doutora"…
- **Só aprende o que é de laudo.** "aprende: comprar pão" é recusado com educação.
- **Aprende com cada laudo pronto** (botão "Laudo de … pronto"):
  - frases mais usadas;
  - a conclusão que a Doutora costuma usar com cada frase (depois oferece: "a senhora costuma concluir … Coloco também?");
  - estruturas que ela sempre tira (oferece tirar ao abrir o exame);
  - textos que ela escreve várias vezes (aparecem em "O que aprendi" com o botão **Aprender**).
- **Rede da Marina (uma camada):**
  - reordena as frases candidatas com o que aprendeu: as escolhidas pela Doutora sobem, as recusadas descem;
  - é treinada a cada escolha. Pesos em `econ.marina.rede`; no app, em tabela própria.
- **Microfone no protótipo:** o quadro do protótipo e as páginas publicadas **bloqueiam o microfone** (o navegador acusa "microphone is not allowed in this document").
  - Para testar a voz de verdade, abra **`Marina-teste-de-voz.html`** no Chrome ou no Edge do PC, com dois cliques.
  - É a mesma Marina, com o laudo do lado em amarelo.
- Testes: `testes/aprendizado.js` (hábitos, rede e conversa: 5 de 5), `cenarios.js` (35 de 35) e `conversa.js`.

## Resumo do laudo e Marina no canto (05/12)
- **"Marina, como está o laudo?"** e variações: "como ficou", "resumo", "me mostra o laudo", "o que falta", "lê o laudo", "como estamos".
  - Ela fala o resumo e mostra um quadro "Resumo do laudo": cada estrutura com Normal, Alterado, Esperando aprovação ou Valores em branco; o que está fora do laudo; a conclusão; e as pendências (no PC, com "Confirmar todas").
  - "Fecha o resumo" fecha só o quadro.
- **Não some ao agir:**
  - Ao abrir paciente ou exame, pedir mudanças, mostrar o resumo ou mudar a agenda, a Marina **vai para o canto superior direito** e continua ouvindo e ajudando, com o app visível.
  - ⤢ (ou "amplia") volta para o meio. ✕ ou "obrigada" dispensa.

## Assistente da médica de ultrassom (05/12, noite)
- **Por que a voz não agia no teste:**
  - No Chrome, a "fala terminou" da Marina às vezes nunca chegava. Ela ficava achando que ainda estava falando e ignorava a Doutora.
  - Corrigido: a referência da fala fica guardada, o tempo de ignorar é o estimado da fala e, se o aviso não vier, um vigia libera o microfone.
  - A tela mostra o que ela ouviu, inclusive quando ignora.
- **Como testar a voz:** dois cliques em `abrir-marina.bat`.
  - Ele sobe um servidor local em http://localhost:8765, onde o navegador libera o microfone, e abre no **Edge**.
  - O Edge tem as vozes neurais naturais femininas **Francisca** e **Thalita**.
  - A Marina prefere essas vozes, depois a voz do Google português. "Marina, qual é a sua voz?" diz qual está usando.
  - No app de verdade: Azure Neural TTS `pt-BR-FranciscaNeural` ou `pt-BR-ThalitaMultilingualNeural`.
- **Conversa inteligente:**
  - Cumprimenta pelo horário. Se a Doutora diz "bom dia" à noite, corrige com carinho.
  - Percebe quando faz tempo que não conversam e se apresenta na primeira vez.
  - Entende cumprimentos informais e formais, despedidas ("até amanhã" → "Descanse bem").
  - Responde às frases do dia a dia da lista da cliente: café, almoço, Wi-Fi, Pix/cartão (lê as formas de pagamento cadastradas), "faz sentido?", "tem um minutinho?" etc.
  - Responde ao preparo dos exames: "qual o preparo do abdome total?" → usual + "confira o protocolo da clínica".
- **Agenda por voz** (exemplos da cliente, em `testes/exemplos.txt`):
  - "como tá minha agenda hoje?", "primeiro horário amanhã", "horário livre hoje à tarde", "quem é o próximo e qual exame";
  - "bloqueia sexta a partir das 14h" (aparece na Agenda com 🔒);
  - "passa o paciente das 15h20 para as 15h40", "encaixa a paciente Ana Clara hoje às 15h…", "cancela o horário das 16h";
  - "adiciona uma observação no agendamento das 14h40 dizendo que precisa de contraste" (aparece no cartão da Agenda com 📝).
- **Laudo por voz:**
  - "abre o modelo de abdome total pro paciente atual";
  - "preenche como exame normal e coloca na conclusão …" (comando composto);
  - "anota aí na descrição do fígado: … compatível com esteatose grau 1" → oferece "Sinais de esteatose grau I." na conclusão;
  - "muda a medida do rim direito para 10,4 por 4,8";
  - "apaga o último parágrafo da vesícula";
  - "troca X por Y no laudo da paciente anterior / da Maria";
  - "lê a conclusão";
  - "pode salvar e finalizar o laudo": no PC, pede "sim", confirma as mudanças, finaliza, aprende e abre o próximo exame.
- **Banco da Doutora:** a cada laudo pronto, guarda as frases usadas por exame, as que vêm juntas e as conclusões habituais.
  - A Marina usa isso para preferir as frases daquele exame e oferecer "costuma vir junto: … coloco também?".
  - Aparece em "O que aprendi".

## Plano da "rede neural" no app de verdade
1. **Agora (protótipo):** memória dos hábitos e uma rede de uma camada treinada pelas escolhas da Doutora.
2. **No app:** um modelo de linguagem pequeno rodando no servidor da clínica (embeddings multilíngues em ONNX, no C#).
   - Ele entende sinônimos e frases parecidas sem regras.
   - Procura no banco de frases da Doutora; nada sai da clínica.
3. **Com algumas centenas de laudos:** re-treinar à noite um classificador com o que ela aceitou e recusou. É a rede aprendendo o método dela.
   - Os dados ficam só no servidor da clínica.

## Comandos testados (`testes/cenarios.js`: 35 de 35 passos certos)
| Tipo | Exemplos |
|---|---|
| Incluir frase | "fígado com esteatose grau 1", "vesícula com cálculo de 1,5 cm", "cisto no ovário direito de 3 cm" |
| Medidas | "rim esquerdo mede nove vírgula oito por quatro vírgula um", "corrige o rim esquerdo para 10 por 4" |
| Trocar palavra | "troca homogênea por heterogênea no fígado" |
| Trocar frase inteira | "troca a frase do baço por baço aumentado" |
| Tirar | "tira a linha da veia porta", "tira o baço", "remove a vesícula", "tira a última", "desfazer" |
| Estrutura normal | "pâncreas normal", "baço normal" (também volta uma estrutura tirada) |
| Texto livre | "escreve bexiga com paredes discretamente espessadas" |
| Conclusão | "conclusão esteatose hepática", "acrescenta na conclusão colelitíase", "conclusão tireoide normal" |
| Ensinar | "aprende: …", "aprende conclusão: …", "quando eu disser X é Y" (e depois usar) |
| Agenda | "marcar Carla Souza amanhã às 9 abdome total", "José chegou", "remarcar Ana para sexta às 10 e meia", "quem é o próximo" |

Exames testados: Abdome total, Tireoide, Transvaginal, Próstata e Mamas.
O resultado completo, com o laudo final de cada exame, está em `testes/resultado.txt`.

## Arquivos
- `motor.js`: entende os comandos (sem internet).
- `kit.js`: sugestões (branch), aprendizado, voz e agenda.
- `build2.py`: gera as telas.
  - Usa as cópias limpas em `base/` mais o motor e o kit.
  - Grava `Laudo`, `Agenda`, `Início` e o celular (`Marina.dc.html`) em `../prototipo/`.
- `Celular.tpl.html`: a tela do celular.
- `modelos.json`, `frases.json`, `conclusoes.json`: dados da Dra. (os mesmos da V005).
- `testes/cenarios.js` e `testes/resultado.txt`: a Dra. "falando" em vários exames (`node testes/cenarios.js`).
- `testes/conversa.js` e `testes/conversa.txt`: uma conversa inteira no celular, com cumprimento, escolha de paciente e exame, perguntas de confirmação, ensino e despedida.
- `V013__marina.rascunho.sql`: **rascunho** da migração.
  - Tabelas: `marina_propostas`, `marina_apelidos`, `marina_frase_usos`, `celulares`, mais a coluna `origem` nas frases e conclusões.
  - Testada sobre V001–V007, incluindo o aviso em tempo real, a confirmação, o bloqueio de mudança depois de decidida, o "sem DELETE" e o laudo assinado.
  - **Não mover para `database/migrations` antes da aprovação.**

## Para o app de verdade (a decidir)
- **Celular:**
  - O app fala com o servidor da clínica pelo serviço na nuvem (ASP.NET Core).
  - Login da Dra. e aparelho autorizado em `celulares` (só o hash do token).
- **Voz:** testar com a voz da Dra. duas opções: Whisper local (privado) e Azure Speech pt-BR com termos médicos.
- **Motor:** portar `motor.js` + `kit.js` para C# (`Core/Marina`). Os cenários de `testes/cenarios.js` viram testes em `tests/Econcenter.Testes`.
- **Migração:** a V013 entra só depois da aprovação, e `VersaoEsperada` passa para 13.
- **Permissão:** `marina_usar` para Médica e Administrador.

## Correções de 05/12 — diálogo por voz
- **Eco:** a Marina guarda o que acabou de falar por 25 s e descarta do microfone trechos de 3 ou mais palavras iguais à fala dela. Também espera 1,2 s depois de terminar de falar.
- **Conversa × laudo:** só vira pedido de laudo o que cita estrutura, exame, verbo de comando ou frase forte do banco. O resto é conversa: "oi", "desculpe" e frases soltas ganham resposta curta, sem abrir "não tenho certeza… é essa?".
- **Sem acúmulo:** "não entendi" no máximo 1 vez a cada 8 s (15 s para palavras soltas).
- **PARE / espera / aguarda / um momento:** ela cala na hora e fica esperando.
- **Interromper:** se a Doutora falar 2+ palavras enquanto a Marina fala, ela para e escuta.
- Teste: `node testes/eco.js` (8 de 8).

## Especificação funcional da Marina — protótipo de 07/12
Tudo está no `kit.js`, com as mesmas regras no PC, no celular e na página de teste (§11). Os estados são os mesmos do módulo `alteracoes-provisorias.js` da biblioteca central.

| Item da especificação | Como testar falando com a Marina |
|---|---|
| §3 Números discretos nas estruturas (só na tela) | "vai para a estrutura 2", "próxima estrutura", "voltar para a estrutura anterior" |
| §4/§6 "Eu quero adicionar uma descrição…" | "eu quero adicionar uma descrição ao fígado" → ela lê as opções do banco → "a segunda" |
| §7 Incluir estrutura nova (no lugar do modelo, campo vazio, provisória) | "adiciona a estrutura apêndice" |
| §9 Confirmar / rejeitar por voz ou clique | "confirma essa alteração", "rejeita essa sugestão", "confirma tudo" |
| §12 Desfazer e restaurar | "desfazer a última alteração", "desfaz a alteração do fígado", "restaura o fígado" |
| §13 Histórico (estado, estrutura, hora, PC/celular, voz/texto/clique) | "mostra o histórico" ou o botão 🕘 Histórico |
| §17 Confirmar estrutura e confirmação final só da médica | "confirma a estrutura 3", "fígado revisado"; "salvar e finalizar" só explica: o exame é confirmado no botão "Confirmar exame" |
| §18 Celular confirma/edita/rejeita, o PC aplica, conflito não sobrescreve | No celular: resumo do laudo → ESPERANDO A DOUTORA |
| §19 Impressão só após confirmar o exame; estados; impressoras da rede | Cartão "Imprimir" no PC: preparado → envio solicitado → enviado à impressora |

Teste automático: `node testes/especificacao.js` (49 de 49). Testes antigos continuam passando.
Ainda falta decidir: §15 (modelo de IA principal + OmniRoute) — qual modelo e quais provedores podem receber dados de saúde.

## Correções do vídeo de 07/12 (tarde)
- **Linhas numeradas** (só na tela, nunca na impressão): "tira a linha 5", "linha 5 remover", "troca a linha 5 por …", "depois da linha 5 escreve …", "lê a linha 5".
- **Ditado livre** ("não presa ao modelo"): o que não está no banco entra do jeito que a Doutora falou, em amarelo, na estrutura citada (ou na selecionada). Se houver algo parecido no banco, a Marina oferece: "sim" usa a do banco; "confirma" fica como a Doutora falou. Conversa ("porque eu acho que…") não vira texto do laudo.
- **Mesma frase em duas estruturas**: vale a estrutura que a Doutora citou ("remover baço não há evidência…").
- **Verbo no fim** ("baço, não há evidência…, remover") e **"rejeitar" / "isso, confirma" sozinhos** funcionam.
- **Exame sem estruturas** (ex.: Partes moles): não sugere Rins nem estrutura de outro exame; o ditado vai para "Descrição".
- **Aviso na página** quando ela é aberta direto do arquivo ou fora do Edge (sem Francisca, microfone pedindo permissão toda hora).
- Teste: `node testes/especificacao.js` → 72 de 72.

## Celular, números das sugestões e comandos de confirmação (07/12, fim da tarde)
- **Celular em 3 abas:** Marina (tela cheia, mãos livres, sem caixa de texto) · Laudo (laudo completo, estruturas e linhas numeradas, amarelo com Confirmar/Editar/Rejeitar, Marcar revisada, Confirmar exame; a Marina fica pequena no canto superior direito; caixa de texto aqui) · Histórico. A mesma visão "Laudo" está na folha Resumo da Marina no PC.
- **Cada sugestão tem número de linha** ("Linha 3 · Tirar esta linha"): "confirmar linha 3", "rejeitar linhas 3 e 7".
- **Por voz, sempre com pergunta antes:** "confirmar revisão da estrutura 2", "confirmar todas as revisões", "confirmar laudo" (só sem sugestão pendente), "imprimir o laudo na impressora da recepção" (só depois de confirmado; diz "enviado à impressora", nunca "impresso").
- **Francisca no app:** no app real (WebView2) a Francisca vem da voz neural da Microsoft (`pt-BR-FranciscaNeural`); ver `docs/historico/2026-12-07-marina/TAREFA.md`.
- Teste: `node testes/especificacao.js` → 96 de 96.

## Tela do laudo, botões e conversa sem cortes (07/12, noite)
- **O laudo ocupa a tela; a Marina fica em miniatura no canto superior direito** (rosto pequeno, o que ela está fazendo e a última fala num balão curto). Assim a Doutora vê as mudanças acontecendo.
  - Tocar no rosto amplia a Marina (tela cheia). O botão ⋯ mostra a caixa de texto, o Histórico, o Desfazer e "Fechar a Marina".
  - O que acabou de entrar no laudo fica **verde por alguns segundos**.
- **Botões pequenos no corpo do laudo**, sem falar com a Marina:
  - **+** no topo: estrutura nova no começo; **+** e **+ Estrutura** no cabeçalho de cada estrutura: linha no fim / estrutura depois desta;
  - em cada linha: **+** (linha nova logo depois), **✎** (editar), **×** (tirar).
  - É ação da própria Doutora: entra direto (sem amarelo), fica no histórico como "clique" e "desfaz" volta. No celular vira pedido ao PC, como as decisões.
- **A Marina não corta mais a Doutora:** ela junta os pedaços da fala e só responde depois de ~1,2 s de silêncio. "Pare" continua imediato.
- **Eco corrigido:** antes, palavras que a Marina tinha falado (até 25 s antes) eram apagadas do que a Doutora dizia ("fígado com esteatose leve" sumia). Agora o filtro só age enquanto ela fala e 3 s depois.
- **"listar tudo do pâncreas"** mostra até 8 opções do banco; "a quarta", "quarta opção", "a sétima" escolhem.
- **"rejeitar linha" / "confirmar linha" sem número:** se só há uma amarela, é ela; se há várias, a Marina pergunta qual ("as amarelas são 2 e 3"). "rejeitar a linha 20 e…" também funciona.
- **Página de teste** (`Marina-teste-de-voz.html`) agora usa **as mesmas telas do protótipo** (laudo + Marina do canto), desenhadas por `mini-dc.js`. Abra pelo `abrir-marina.bat` (Edge, http://localhost:8765), **não** pelo arquivo na pasta Downloads.

## Conclusão com botões e pesquisa manual; editar por voz; desfazer qualquer ação (07/12, noite)
- **Conclusão:** **+** acrescenta e **✎** edita. As duas caixas têm a **pesquisa manual no banco**, com as mesmas regras da tela Laudos do PC:
  - conclusões do exame aparecem a partir de 2 letras; escolher junta ao texto (e troca o "dentro dos limites da normalidade");
  - "Sugestões das frases usadas" (ex.: hemangioma) aparecem como botões laranja embaixo da conclusão.
- **Linhas:** as caixas de **+** e **✎** também têm a pesquisa nas frases da Dra. daquela estrutura (todas aparecem com a busca vazia; mostra "sugere na conclusão"). Escolher põe a frase com os campos de valor dela.
- **Editar por voz** (no vídeo, "editar" não funcionava):
  - "editar" → edita a sugestão amarela mais recente: "O que eu escrevo na linha 1?" e o que a Doutora fala em seguida vira o texto (continua amarelo);
  - "editar linha 3" → abre a caixa de edição no laudo (com a pesquisa); "editar linha 3 para …" → troca direto;
  - também vale para a sugestão de estrutura nova (o texto vira a primeira linha dela).
- **Desfazer qualquer ação deste laudo** (no vídeo, depois de rejeitar, ela dizia "não tem nada para desfazer"). Cada "desfaz" volta um passo:
  - rejeitar → a sugestão volta em amarelo;
  - confirmar → o laudo volta a como estava e a sugestão volta em amarelo;
  - sugerir → a sugestão sai; editar → volta o texto anterior;
  - botões da Doutora, revisão e confirmação do exame também se desfazem.
  - Também entende "tem sim, você rejeitou", "traz de volta", "agora quero desfazer o rejeitar".

## Catálogo de comandos e "só lê quando a Doutora pede" (07/12, 22h)
- **Catálogo completo:** `COMANDOS.md` (nesta pasta) e o quadro "Comandos da Marina" na página de teste. "o que eu posso falar" / "ajuda" abre o quadro.
- **Ela não lê nada sozinha.** Quando não tem certeza, ou quando a Doutora pede uma lista, mostra até 12 opções numeradas na tela:
  - "coloque a terceira", "coloque a terceira, a quarta e a quinta", "a 2 e a 5";
  - "ler a primeira", "ler a terceira e a quarta", "ler as opções";
  - "mais opções" (próximas 12), "nenhuma".
- **Listas:** "adicionar estrutura" (estruturas que faltam), "adicionar linha (no fígado)", "quais frases tem do baço", "me lembra as frases", "quais conclusões eu tenho", "procura cisto".
- **Ler:** "ler linha 3", "o que está na linha 3", "como está a linha 3", "ler linhas 3 e 4", "ler da linha 3 até a 5", "ler a última linha do fígado", "ler o fígado", "ler a conclusão", "ler o laudo todo", "ler as sugestões", "repete".
- **Editar:** "corrige a linha 4" (pergunta o texto), "a linha 3 fica …", "adicionar linha depois da linha 2" (pergunta o texto e abre a caixa com pesquisa), "tira as linhas 5 e 6", "tira a última linha", "remove a estrutura 5", "preencher normal o fígado", "editar a conclusão", "acrescenta na conclusão …".
- **Revisar:** "marcar como revisada", "marca o fígado como revisado", "mamas revisadas", "desmarcar revisada do fígado".
- **Outros:** "reabrir o laudo", "fecha o histórico", "vai para a linha 7".
- **Correções do vídeo das 21h53:**
  - "abri Maria gracias" e só "Maria Graças" abrem a paciente (aceita nome parecido);
  - "linha um, confirmar" é comando, não ditado;
  - "M 17" usa a frase de código M17;
  - a vírgula e o ponto do reconhecimento de voz não atrapalham ("Adiciona estrutura, fígado.");
  - "como está o laudo" é o resumo, não cumprimento;
  - pedidos longos para a Marina ("eu quero que você…") não viram texto no laudo;
  - se a Doutora começa a falar, a Marina se cala;
  - "pare" no começo de uma frase também cala;
  - a falha passageira de internet do reconhecimento não aparece mais como erro (só se repetir três vezes em 30 s).

## Texto livre só com "escreve" (07/12, 22h20)
- **A Marina só escreve texto livre no laudo quando a Doutora pede**, começando com "escreve" (ou anota, coloca, acrescenta, adiciona…).
  - Sem isso, ela usa só frases do banco. Se não tiver certeza, mostra as opções; a primeira, a mais parecida, vale com "sim".
  - Se não entender, ela explica como pedir. No vídeo, "rejeita linha um…" tinha virado texto em "Descrição": isso não acontece mais.
- **Vários comandos na mesma frase:** "rejeita linha 1, rejeita linha 2, rejeita linha 3" rejeita as três.
- **Comando seguido de conversa:** "rejeitar linha um, não peguei…" faz só o comando.
- **"pare" no fim da frase:** ela não faz nada e se cala.
- **"eu não pedi isso" / "você entendeu errado":** ela explica como desfazer.
- **Página de teste:** botão "↺ Recomeçar o teste" apaga as sugestões, o histórico e os laudos guardados no navegador. As amarelas antigas de "Descrição" eram de testes anteriores.

## Voz da própria Marina misturada com a da Doutora (07/12, 22h40)
- No vídeo das 22h22, o microfone pegou a voz da Marina saindo das caixas de som e juntou com o pedido da Doutora. Exemplos:
  - "Certinho doutora confirmado em fígado, Marina fígado revisado";
  - "Prontinho, doutora. Rejeitei a sua. Obrigado, Marina. Abri Maria graças".
- **Agora:**
  - quando a frase tem "Marina, …" no meio, vale só o que vem a partir de "Marina";
  - frase que começa como resposta dela ("pronto/certinho/desculpe… doutora") é ignorada; se depois vier um pedido da Doutora, só o pedido vale;
  - "… pare, vesícula biliar marcar revisada": vale o que vem depois do "pare";
  - a voz dela não interrompe a própria fala.
- **Revisar:** "vesícula biliar, marca revisada" e "fígado marcar como revisado" também funcionam.
- **Dica:** com fone de ouvido (o headset da lista de saídas de som) o microfone não ouve a Marina.

## Especificação técnica, caixas de valor, ligar/desligar (08/12, madrugada)
- **Especificação técnica recebida:** `ESPECIFICACAO-TECNICA.md`. Avaliação (o que já existe no app, o que reaproveitar,
  o que falta e o ajuste do plano): **`AVALIACAO-TECNICA.md`**. Nada do app foi alterado.
- **Caixas de valor** no laudo da Marina iguais às da tela do PC (laranja com "—"). O valor digitado entra direto
  (Enter ou sair da caixa), a linha fica verde e "desfaz" volta.
- **Valores por voz:**
  - "mostrar os campos vazios";
  - "linha 8, primeiro valor 10,5" e "o segundo valor da linha 8 é 4,2" (os dois ficam numa sugestão só);
  - sem dizer a linha, ela só age se houver uma linha com campo na estrutura; senão, pergunta qual. Nunca inventa número.
- **Ligar/desligar a Marina:** "Marina, desativar" / "quero trabalhar manualmente" / botão ⏻ no canto.
  - Desligada, ela não cria nada, mas os botões do laudo continuam funcionando.
  - "Marina, ativar" / "pode voltar a me ajudar" religa sem mexer no que foi feito à mão.
- **"escreve …"** põe o texto do jeito falado: na estrutura dita, na selecionada, ou em "Descrição". Sem estrutura clara, pergunta.
  - Não oferece mais a frase do banco depois de "escreve".
  - "escreve bexiga cheia" não cai mais na pergunta de preparo do exame.
- **Vídeo das 22h47:**
  - "então quarta opção" e "é abri Maria" funcionam (palavras de apoio no começo);
  - "a caixa de som está atrapalhando, mas enfim, remover linha 10" faz só o comando do fim;
  - "remover linha 10" de uma linha ainda em amarelo rejeita essa sugestão;
  - "adicionar linha bexiga" lista as frases da bexiga; "adicionar linha <texto>" escreve o texto.

## Mover linhas e estruturas, celular e impressão (08/12, madrugada)
- **Mover:** botões ↑ ↓ na linha e na estrutura entram direto (PC e celular), uma casa por toque, e param na ponta
  (última/primeira linha da estrutura; última/primeira estrutura do laudo). "desfaz" volta.
- **Voz:** "mover linha 7 pra baixo", "desce a linha 7 duas vezes", "mover linha 7 para depois da 9",
  "substituir linha 5 com a 8" (trocam de lugar), "mover a linha 7 para o fígado" (pergunta antes), "sobe a estrutura 3",
  "mover o baço para depois do fígado", "troca as estruturas 2 e 3". Fica em amarelo, mas sem cartão: a linha já aparece no
  lugar novo com o selo "↕ ✓ ✕". Repetir o pedido atualiza a mesma sugestão.
- **Celular:** a linha mostra só "+" e "‹"; tocar "‹" ou arrastar para a esquerda revela Subir, Descer, Editar e Tirar.
  Fila de pacientes igual à do PC (posição, chegou, exames prontos, "Mudar a ordem ‹ ›"). Impressão depois de confirmado:
  impressora da clínica ou folha A4 no celular (imprimir/salvar PDF).
- **Biblioteca 1.1.0:** `js/ordenacao.js` e `Ordenacao.cs` (o app usa na Parte 05b).
- **Impressão no celular:** três opções, por botão ou voz: "imprimir no PC" (fica na **fila de impressão do PC**, para qualquer
  pessoa com acesso imprimir; o canto da Marina no PC mostra "🖨 N para imprimir"), "imprimir no celular" e "gerar PDF".
  A folha A4 segue as regras da impressão do PC (cabeçalho, "Continuação", 2 colunas, sem cortar frase, "Página N de M").
- Teste: `node testes/especificacao.js` → 322 de 322 (cenários 35/35, aprendizado 5/5, eco 8/8).
