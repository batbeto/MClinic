# Econcenter — auditoria de usabilidade clínica (roteiro do ChatGPT, feita no código real)

Esta auditoria segue o roteiro de usabilidade do ChatGPT: 7 áreas, nota por componente, 5 piores problemas, exemplos de erro clínico, recomendações em ordem e veredito. Ela substitui a primeira avaliação (`Econcenter-usabilidade-avaliacao-hostil.md`) e acrescenta o editor, a Marina, o construtor de modelos, o prontuário e o envio.

**Método:**
- **Percurso cognitivo** do fluxo paciente → agenda → laudo → assinatura → entrega, lido nas telas reais (51 componentes Blazor).
- **Avaliação por heurísticas** (Nielsen) e pela WCAG 2.2 AA.
- **Comparação** com o protótipo aprovado e com as regras do projeto.

**O que NÃO foi feito (o roteiro pede, e só se faz com gente e com o app rodando):**
- teste de tarefas com a recepção, a médica e a auxiliar;
- medida de tempo, cliques e erros;
- teste da voz da Marina em sala real;
- uso do celular Android (a tela do celular é a página `parear.html` + a página da nuvem; não a vi rodando).

As notas abaixo são de inspeção, não de teste com usuários.

## Veredito

**REJEITAR para uso com pacientes reais**, até corrigir os dois P0 de entrega e assinatura.
**APROVAR COM RESTRIÇÕES** para a validação supervisionada em paralelo, desde que:
- a mensagem automática de resultado fique **desligada**;
- toda entrega seja conferida por uma pessoa.

O editor de laudo e a Marina têm boa base: salvamento automático, sugestões em amarelo até a médica confirmar, Desfazer e histórico.
O problema está **nas portas de saída**:
- um clique assina todos os laudos do atendimento e pode disparar o envio ao paciente;
- o envio pelo WhatsApp não mostra para quem vai;
- as conferências que já existem no Core (termos críticos, lateralidade, nomes parecidos) **não estão ligadas a nenhuma tela**.

## Notas por componente (0–10)

| Componente | Nota | Resumo |
|---|---|---|
| Interface e layout | 6,5 | Hierarquia clara e linguagem boa; letras de 10–12,5 px em cerca de 95 lugares; botões abaixo de 44 px; quase nada pelo teclado |
| Editor de laudo | 7,0 | Salvamento automático ("Salvo automaticamente" / "Não salvou — veja o aviso"), trava "em edição" entre computadores, conflito com "Recarreguei: confira", prévia A4 feita com o mesmo documento do PDF. Contra: 30 ações numa tela, sem etapa de conferência |
| Marina (voz) | 7,0 | Sugestão em amarelo até confirmar; por sugestão: Confirmar, Confirmar e ensinar, Editar, Rejeitar; Desfazer passo a passo; histórico com PC ou celular. Contra: "Confirmar todas as sugestões" aceita tudo de uma vez, sem destacar números nem lado |
| Agenda | 6,0 | Marca sem travar, encaixe de urgência visível, cancelar com Desfazer, pagamento na linha. Contra: homônimo sem data de nascimento; sobreposição sem contagem visível; pelo menos 5 cliques por paciente |
| Construtor de modelos (Exames) | 6,0 | Modelos, frases e palavras-chave num só lugar, com mensagens claras. Contra: não diz que mudar o modelo **não altera laudos já feitos** (o sistema copia o modelo, mas a tela não conta); sem aviso de modelo incompleto ou contraditório |
| Prontuário do paciente | 5,5 | "Todos os exames · clique para ver o laudo" na ficha. Contra: sem data de nascimento nas listas; `NomesParecidos` existe e não é usado; sem detectar nem juntar cadastros duplicados |
| Prevenção de erros e ações sem volta | 4,0 | Reabrir exige motivo (bom). Contra: assinar e enviar sem porta de conferência; envio sem mostrar o destinatário; conferências do Core desligadas da tela |
| Celular (Android) | não avaliado | Não vi rodando |

**Média dos componentes avaliados: 6,1. Com o peso da segurança do paciente: 5,5.**

## Os 5 problemas mais sérios

### 1. (P0) Um clique assina todos os laudos do atendimento e pode mandar ao paciente
- **Onde:** `Paginas/Laudos.razor` 239–245 ("Assinar com certificado digital", "Assinar à mão (papel)", "Assinar e finalizar (médica)") → `Assinar()` 677–685 → `LaudoRepositorio.AssinarAsync(atendimento)` + `EntregaResultado.AposAssinarAsync`. Com a automática de "Resultado" ligada, o link é publicado e a mensagem sai sozinha.
- **Erro clínico possível:** paciente com 3 exames; a médica revisa o primeiro e o segundo, clica em "Assinar e finalizar" e assina também o terceiro, que ela não abriu. Ele tinha um "esquerdo" ditado errado. O laudo chega ao paciente minutos depois.
- **Correção:**
  - antes de assinar, uma tela "Conferir antes de assinar" com a lista dos exames do atendimento, marcando os que a médica não abriu nesta sessão;
  - os alertas da `ConferenciaLaudo` (termos críticos, lateralidade, medida sem unidade, estrutura obrigatória vazia);
  - "Assinar estes N laudos" só depois de rolar e ver cada um;
  - publicar e enviar ao paciente vira um **segundo passo**, nunca automático no mesmo clique.

### 2. (P0) Enviar pelo WhatsApp sem mostrar para quem
- **Onde:** `Paginas/Laudos.razor` 269–270 ("Enviar link" / "Enviar PDF pelo WhatsApp") → `EnviarResultado` 710: envia direto.
- **Erro clínico possível:** o número do cadastro é antigo (agora é de outra pessoa) e o laudo de ultrassom transvaginal vai para um desconhecido. Fere a LGPD e a confiança na clínica, e não tem volta.
- **Correção:** confirmação com **nome do paciente + data de nascimento + número mascarado (…-4321) + o que vai (link ou PDF, quais exames)**, e um botão "Enviar" sem atalho. Na primeira entrega para um número, pergunte "Este número é do paciente?". Registre quem confirmou.

### 3. (P0) Paciente errado: homônimos sem data de nascimento e duplicados sem tratamento
- **Onde:** `Paginas/Agenda.razor` 217–219: a busca mostra nome, código e telefone. `NomesParecidos` (Core) não é chamado em nenhuma tela. Não há juntar cadastros.
- **Erro clínico possível:** duas "Maria José da Silva"; o exame é marcado na errada e o laudo e o histórico ficam misturados entre as duas fichas.
- **Correção:**
  - data de nascimento e idade em toda lista e em toda faixa de paciente;
  - aviso "nome parecido com N cadastros: confira a data de nascimento" ao marcar e ao cadastrar;
  - ação "Juntar cadastros duplicados" (só administradora, com prévia e Desfazer).

### 4. (P1) "Confirmar todas as sugestões" da Marina aceita em lote
- **Onde:** `Laudos/FaixaMarina.razor` 12–15.
- **Erro clínico possível:** ditado "três vírgula dois centímetros, rim direito"; a transcrição sai "32 cm, rim esquerdo" em amarelo. Com 6 sugestões na fila, a médica aperta "Confirmar todas".
- **Correção:**
  - em "Confirmar todas", mostrar a lista resumida com **números e lado (direito/esquerdo) em destaque**;
  - bloquear o lote quando houver medida ou lateralidade (essas vão uma a uma);
  - a regra de que a Marina só transcreve e não interpreta continua; aqui o assunto é a revisão humana.

### 5. (P1) Trabalho perdido ou erro genérico fora do laudo + uso só pelo mouse
- **Onde:** `wwwroot/index.html` 18 ("Algo deu errado. Recarregar") e nenhuma proteção de erro por tela. O aviso de conflito com outro computador está em 3 arquivos. Enter salva em 4 lugares e o cursor vai sozinho ao campo certo em 2.
- **Efeito:** na agenda e no cadastro, uma queda de rede apaga o que estava digitado; a recepção faz pelo menos 5 cliques por paciente, com fila no balcão.
- **Correção:** proteção de erro por tela, sem perder o digitado ("Sem conexão agora; o que você digitou continua aqui"); conflito tratado em componente único; foco, Enter, Esc, setas e F2 (marcar).

## Complexidade e excesso de carga

- **Tela do laudo:** 30 ações juntas (pronto, reabrir, enviar à médica, 3 jeitos de assinar, link, PDF, guardar, tirar do ar, comparar, prévia, imprimir, conferir impressão). Proposta: faixa de etapas **Preencher → Conferir → Assinar → Entregar**, mostrando só as ações da etapa; o resto em "Mais".
- **Três botões de assinar visíveis ao mesmo tempo:** mostrar só o que vale para a clínica (definido em Configurações).
- **Construtor de modelos:** 14 campos no pop-up do exame. Dividir em "Básico" e "Avançado" e explicar em uma linha que mudanças valem para laudos novos.
- **Agenda:** está enxuta. O que falta é teclado e identificação, não cortar coisas.

## Recomendações em ordem (segurança do paciente → impacto → esforço)

| # | O que | Segurança | Impacto no fluxo | Esforço |
|---|---|---|---|---|
| 1 | Envio com confirmação de destinatário (nome + nascimento + número mascarado) e automática desligada por padrão | Alta | Baixo (+1 clique) | Pequeno |
| 2 | "Conferir antes de assinar": lista dos exames, exames não abertos marcados, alertas da `ConferenciaLaudo`; assinar ≠ enviar | Alta | Médio | Médio |
| 3 | Data de nascimento e idade em todas as listas e faixas + aviso de nomes parecidos | Alta | Baixo | Pequeno |
| 4 | "Confirmar todas" da Marina com números e lado em destaque; lote bloqueado com medida ou lateralidade | Alta | Baixo | Pequeno |
| 5 | Faixa fixa do paciente e exame no laudo (nome, nascimento, exame, lado) | Alta | Baixo | Pequeno |
| 6 | Proteção de erro sem perder o digitado + conflito em todas as telas | Média | Médio | Médio |
| 7 | Teclado (foco, Enter, Esc, setas, F2) + "Salvando…" com trava | Baixa | Alto | Médio |
| 8 | Laudo por etapas; um botão de assinar conforme a configuração | Média | Alto | Médio |
| 9 | Letras ≥ 14 px, alvos ≥ 44 px, opção "texto grande" | Baixa | Médio | Pequeno |
| 10 | Juntar cadastros duplicados; aviso "vale para laudos novos" no construtor | Média | Baixo | Médio |

## Como medir depois (o que o roteiro pede e ainda falta)

Teste com as 4 pessoas, 5 tarefas cronometradas, antes e depois:
1. marcar paciente já cadastrado;
2. cadastrar paciente novo homônimo;
3. laudar 3 exames do mesmo paciente com a Marina;
4. conferir e assinar;
5. entregar pelo WhatsApp.

Para cada tarefa, registrar tempo, cliques, erros e se a pessoa percebeu o erro sozinha.
Erros plantados de propósito, em base de teste:
- homônimo;
- lado trocado na transcrição;
- número de telefone trocado.

Critério de aceite: **nenhum erro plantado chega ao "Enviar" sem ser notado**.
