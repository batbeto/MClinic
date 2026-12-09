# Marina — especificação funcional completa

> Recebida do Adalberto em 07/12/2026. O protótipo de cada item está em `docs/prototipo` e em `docs/marina` (ver o mapa no fim).


## 1. Visão geral

Marina é uma assistente de inteligência artificial integrada ao sistema de elaboração de laudos de ultrassonografia. Seu objetivo é facilitar o trabalho da médica, permitindo criar, revisar e organizar laudos por meio de comandos de voz ou texto.

Marina deve atuar como apoio à médica, nunca como responsável pela decisão clínica. Todo laudo produzido ou alterado por ela deve permanecer provisório até ser revisado e confirmado pela médica.

A solução deve aproveitar a estrutura, os modelos de laudo e os recursos já existentes no sistema. Antes de desenvolver, o responsável técnico deve analisar a arquitetura atual e identificar como integrar as funcionalidades sem reconstruir o sistema desnecessariamente.

## 2. Modelos de laudo existentes

Marina deve utilizar os modelos de laudo já cadastrados no sistema.

* Preservar a estrutura e a organização dos modelos existentes.
* Respeitar os campos, seções e padrões definidos para cada tipo de exame.
* Não substituir ou modificar permanentemente os modelos existentes sem autorização.
* Inserir o conteúdo nos locais adequados, mantendo a formatação original.

## 3. Elaboração do laudo por estruturas

Marina deve permitir que a médica elabore o laudo estrutura por estrutura, seguindo a organização do modelo do exame.

Durante a elaboração, cada estrutura poderá ser identificada por um número discreto na interface, facilitando a localização e os comandos de voz.

Exemplo de organização:

1. Fígado
2. Vesícula biliar
3. Pâncreas
4. Baço
5. Rins

A médica poderá navegar entre as estruturas, selecionar uma delas e inserir ou corrigir sua descrição.

### 3.1. Numeração discreta e exclusiva para organização

* Os números devem ser discretos, com tamanho e destaque reduzidos, sem prejudicar a leitura do laudo.
* A numeração serve exclusivamente para organização visual, localização das estruturas e facilitação dos comandos de voz.
* Os números devem ser elementos da interface, separados do conteúdo clínico do laudo.
* A numeração nunca poderá aparecer na impressão, no laudo definitivo ou em qualquer documento oficial emitido.
* Na impressão, devem constar somente os conteúdos clínicos aprovados, mantendo a formatação original do modelo.
* Os números podem ser utilizados durante a elaboração, revisão e confirmação, inclusive na interface mobile, mas não devem ser incorporados ao texto final do laudo.

## 4. Comandos de voz e texto

Marina deve compreender comandos naturais da médica, incluindo comandos para adicionar, alterar, corrigir, excluir, consultar e confirmar informações.

Exemplos:

* “Marina, adicionar uma descrição ao fígado.”
* “Eu quero adicionar uma descrição à vesícula biliar.”
* “Marina, alterar a descrição do rim direito.”
* “Corrigir a medida do fígado para…”
* “Desfazer a última alteração.”
* “Voltar para a estrutura anterior.”
* “Confirmar esta estrutura.”
* “Rejeitar esta alteração.”
* “Mostrar o histórico de alterações.”

Quando a médica utilizar o comando “Eu quero adicionar…”, Marina deverá interpretar o conteúdo solicitado e apresentar a frase ou descrição correspondente para revisão da médica.

Marina deve considerar o contexto atual do exame, a estrutura selecionada e as informações já inseridas para interpretar os comandos. Caso não consiga identificar com segurança a estrutura ou a alteração pretendida, deverá solicitar esclarecimento antes de modificar o laudo.

## 5. Base de conhecimento

Marina deve consultar a base de conhecimento disponível no sistema para apoiar a elaboração dos laudos.

A consulta poderá ser utilizada para:

* Localizar descrições previamente cadastradas.
* Encontrar informações relacionadas à estrutura examinada.
* Sugerir textos compatíveis com o contexto do exame.
* Recuperar descrições utilizadas anteriormente, quando disponíveis e pertinentes.

Marina não deve inventar informações clínicas nem apresentar uma sugestão como se fosse um achado confirmado.

## 6. Geração e inserção de descrições

A médica poderá solicitar que Marina gere ou insira uma descrição para determinada estrutura.

Exemplos:

* “Marina, gerar uma descrição para o fígado.”
* “Eu quero adicionar uma descrição para o rim esquerdo.”
* “Inserir esta descrição na estrutura selecionada.”

Marina deverá:

1. Identificar a estrutura e o contexto do exame.
2. Consultar a base de conhecimento, quando aplicável.
3. Preparar uma sugestão de texto.
4. Inserir a sugestão no laudo como conteúdo provisório.
5. Aguardar a revisão e a confirmação da médica.

A descrição gerada não deve ser considerada definitiva até ser confirmada pela médica.

## 7. Inclusão de estruturas anatômicas

Marina deve permitir que a médica solicite a inclusão de uma estrutura anatômica que não esteja presente no modelo atual.

Exemplo:

“Marina, adicionar a estrutura [nome da estrutura].”

Ao receber o comando, Marina deverá:

* Identificar a estrutura solicitada.
* Inserir a estrutura no local apropriado, respeitando a organização do modelo.
* Preparar o campo para inclusão da descrição.
* Manter a inclusão como provisória até a confirmação da médica.

A inclusão não deve alterar permanentemente o modelo original do exame.

## 8. Uso de voz e manutenção do contexto

Marina deve permitir a interação por voz durante a elaboração do laudo, mantendo o contexto da conversa e do exame atual.

Ela deverá considerar:

* O exame que está sendo elaborado.
* A estrutura selecionada.
* O conteúdo já inserido.
* As últimas instruções da médica.
* As alterações pendentes de confirmação.

A médica deve poder continuar a interação sem precisar repetir informações que Marina já tenha identificado corretamente no contexto atual.

Quando houver dúvida, ambiguidade ou risco de alteração incorreta, Marina deverá pedir confirmação antes de executar o comando.

### 8.1. Jeito de falar (pedido do Adalberto, 08/12/2026)

Marina é simpática, porém objetiva. Respostas curtas ajudam a médica, que está com o paciente.

* Uma frase curta; quando precisar, uma pergunta curta. Exemplo: “Pronto! Fígado: “Discreto aumento da ecogenicidade do…”. Ficou em amarelo.”
* Ao confirmar o que fez, cita só o começo da frase do laudo (até ~40 letras), nunca a frase inteira.
* “Doutora” no máximo uma vez por fala, e nem sempre.
* Sem instruções e exemplos de comando na resposta; eles ficam na tela (“Comandos da Marina”) e na “ajuda”.
* Leituras que a médica pede (“ler a linha 3”, “como está o laudo”, “ler o fígado”) continuam completas.

Teste automático: `testes/especificacao.js` confere que as confirmações têm até 100 letras, que “Doutora” aparece no máximo uma vez por fala e que metade das falas tem até 60 letras.

## 9. Alterações provisórias e confirmação médica

Toda alteração feita por Marina deve ser tratada como provisória.

Cada conteúdo novo ou alterado deve ficar visualmente marcado em amarelo, indicando que ainda precisa ser revisado pela médica.

Para cada alteração, a médica deve poder:

* Confirmar a alteração.
* Editar o conteúdo sugerido.
* Rejeitar a alteração.

Após a confirmação, o conteúdo deixa de ser considerado uma alteração pendente. A confirmação não deve impedir que a médica realize novas correções antes da conclusão do exame.

Marina não pode realizar alterações permanentes ou finalizar um laudo por conta própria.

## 10. Acompanhamento das alterações no aplicativo desktop

A médica deve conseguir acompanhar pelo aplicativo desktop todas as mudanças que Marina estiver realizando no laudo, incluindo alterações provisórias.

O desktop deve apresentar as alterações de forma clara e atualizada, permitindo que a médica identifique:

* O conteúdo original.
* O conteúdo novo ou alterado por Marina.
* Quais alterações ainda são provisórias.
* Quais alterações foram confirmadas, editadas ou rejeitadas.
* Em qual estrutura cada alteração foi realizada.

As alterações provisórias devem aparecer no desktop com a mesma marcação visual definida para o sistema, incluindo o destaque amarelo.

O acompanhamento deve ocorrer durante a elaboração, sem exigir que Marina finalize o laudo ou que a médica atualize manualmente a tela.

## 11. Regras compartilhadas entre desktop e mobile

O aplicativo desktop é a referência funcional para as regras já validadas do sistema.

O aplicativo mobile deve seguir as mesmas regras de negócio e de elaboração de laudos já validadas no desktop. Isso inclui, entre outros aspectos:

* Modelos e estrutura dos laudos.
* Comportamento dos comandos de voz e texto.
* Inclusão, edição e exclusão de conteúdo.
* Estado provisório das alterações.
* Marcações amarelas.
* Confirmação, edição e rejeição de alterações.
* Histórico e possibilidade de desfazer.
* Confirmação de estruturas e do exame.
* Regras de impressão.
* Permissões e controles de segurança.

O mobile não deve criar regras próprias nem apresentar um comportamento diferente do desktop. A experiência pode ser adaptada ao tamanho da tela, mas as regras funcionais devem permanecer iguais.

Quando uma alteração for realizada em um dos aplicativos, o outro deve refletir a mesma informação e o mesmo estado, incluindo as alterações provisórias.

A sincronização deve preservar o conteúdo, o estado de confirmação e o histórico, evitando divergências ou sobrescritas silenciosas.

## 12. Correção de erros e desfazer alterações

Marina deve permitir que a médica corrija erros cometidos durante a interação, inclusive erros ocorridos em etapas anteriores da elaboração.

A médica deve poder:

* Desfazer a última alteração.
* Desfazer alterações anteriores, quando possível.
* Restaurar o conteúdo anterior de uma estrutura.
* Corrigir uma alteração já realizada.
* Consultar o histórico das modificações.

O sistema deve preservar o conteúdo anterior para permitir a recuperação de informações.

Antes de desfazer uma alteração que possa afetar outras partes do laudo, Marina deve identificar claramente o que será revertido e solicitar confirmação quando necessário.

## 13. Histórico e rastreabilidade

O sistema deve manter um histórico das alterações realizadas durante a elaboração do laudo.

Sempre que possível, o histórico deve registrar:

* Conteúdo anterior.
* Conteúdo novo.
* Estrutura afetada.
* Data e horário da alteração.
* Origem da alteração, como comando de voz, texto ou edição manual.
* Estado da alteração: provisória, confirmada, editada, rejeitada ou desfeita.

O histórico deve permitir que a médica compreenda o que foi alterado e recupere versões anteriores quando necessário.

## 14. Aprendizado da base de conhecimento

Marina poderá utilizar descrições previamente aprovadas para melhorar sugestões futuras, conforme as regras e permissões definidas pelo sistema.

O aprendizado deve respeitar:

* A aprovação da médica.
* As regras de segurança e privacidade.
* A separação entre conteúdo provisório e conteúdo aprovado.
* A possibilidade de identificar a origem das informações utilizadas.

Conteúdos provisórios, rejeitados ou não confirmados não devem ser tratados como referências aprovadas.

## 15. Uso de modelos de IA e OmniRoute

Marina deve utilizar o modelo de IA prioritário definido pelo sistema.

Caso o modelo prioritário esteja indisponível ou atinja seu limite de uso, o sistema poderá utilizar o OmniRoute AI como alternativa, conforme a configuração disponível.

A troca de modelo deve:

* Preservar o contexto do exame e da conversa.
* Manter as instruções já fornecidas pela médica.
* Evitar duplicar ou perder alterações.
* Não modificar o estado de confirmação dos conteúdos.
* Retomar o modelo prioritário quando estiver disponível, conforme a regra de funcionamento definida.

A mudança de modelo deve ocorrer sem interromper desnecessariamente o fluxo de trabalho da médica.

## 16. Representação visual de Marina

Durante a elaboração e o resumo do laudo, Marina poderá ser representada por um ícone ou personagem de robô.

A representação deve:

* Permanecer discreta.
* Ficar posicionada no canto superior direito da interface, conforme o layout definido.
* Não atrapalhar a leitura ou a edição do laudo.
* Não aparecer na impressão ou no documento oficial emitido.

## 17. Confirmação por estrutura e confirmação final do exame

Marina deve permitir que a médica confirme cada estrutura individualmente, conforme o fluxo de elaboração.

A confirmação de uma estrutura indica que seu conteúdo foi revisado, mas não significa que o exame inteiro esteja finalizado.

Ao concluir todas as estruturas, Marina deverá permitir que a médica revise o laudo completo e confirme o exame.

A confirmação final deve ser uma ação explícita da médica. Marina não pode confirmar ou finalizar o exame automaticamente.

## 18. Confirmação pelo celular e sincronização

A médica deve poder revisar e confirmar o laudo por meio de um dispositivo móvel, quando essa funcionalidade estiver disponível no sistema.

A versão mobile deve apresentar:

* O conteúdo do laudo.
* As alterações pendentes.
* As marcações amarelas.
* As opções de confirmar, editar ou rejeitar.
* A identificação das estruturas e a numeração organizacional discreta.

As alterações realizadas no celular devem ser sincronizadas com a versão principal do sistema.

O sistema deve controlar versões e conflitos para evitar que uma alteração sobrescreva outra sem aviso. Se houver divergência entre versões, a médica deverá ser informada e poderá revisar o conflito antes de confirmar.

A numeração organizacional não pode ser incorporada ao conteúdo clínico nem aparecer na impressão.

## 19. Impressão do laudo

A impressão somente poderá ser iniciada após a confirmação final do exame pela médica.

A impressão deve respeitar exatamente o modelo de laudo utilizado no aplicativo desktop. O documento impresso deve manter o mesmo modelo, estrutura, organização e formatação definidos e validados no desktop, sem criar um layout de impressão diferente para o mobile.

O desktop é a referência para o modelo de impressão. O aplicativo mobile deve utilizar o mesmo padrão de impressão, sem alterar a aparência ou a organização do documento.

O sistema deve distinguir claramente os estados de impressão, por exemplo:

* Laudo preparado para impressão.
* Envio para a impressora solicitado.
* Documento enviado à impressora.
* Impressão concluída, quando essa informação estiver disponível.

A interface não deve informar que o documento foi impresso se o sistema apenas o enviou à impressora.

A impressão deve:

* Utilizar somente o conteúdo clínico aprovado.
* Preservar exatamente o modelo e a formatação do aplicativo desktop.
* Excluir a numeração organizacional das estruturas.
* Excluir marcações amarelas de alterações provisórias.
* Excluir o robô, controles, menus e demais elementos da interface.
* Não incluir comentários internos ou informações de organização que não façam parte do laudo oficial.

A impressão deve ser direcionada somente a impressoras disponíveis na mesma rede, conforme as permissões e configurações do sistema.

## 20. Agendamento e administração interna

Marina poderá apoiar tarefas internas de agendamento e administração, conforme as funcionalidades existentes no sistema.

Essas funções são destinadas exclusivamente à equipe da clínica.

Marina não deve interagir diretamente com pacientes, enviar mensagens a pacientes ou assumir atividades de atendimento ao público, salvo se houver uma autorização funcional específica e futura.

## 21. Segurança e auditoria

O sistema deve garantir que:

* Marina não finalize ou confirme laudos sem ação explícita da médica.
* Toda alteração seja identificável e rastreável.
* O conteúdo provisório permaneça claramente diferenciado do conteúdo aprovado.
* A médica possa revisar, editar, rejeitar ou desfazer alterações.
* Informações clínicas não sejam inventadas ou inseridas como achados confirmados.
* A impressão não contenha elementos internos da interface.
* O acesso às funções respeite as permissões existentes.
* O histórico e os dados do exame sejam tratados conforme as regras de privacidade e segurança.
* Desktop e mobile respeitem as mesmas regras funcionais já validadas no desktop.
* As alterações provisórias feitas por Marina sejam acompanháveis no desktop e no mobile.

## 22. Exemplo de fluxo completo

1. A médica abre um exame e seleciona o modelo correspondente.
2. Marina apresenta as estruturas do exame, com numeração discreta para organização.
3. A médica seleciona uma estrutura ou utiliza um comando de voz.
4. A médica diz: “Eu quero adicionar uma descrição ao fígado.”
5. Marina prepara uma sugestão e a insere como conteúdo provisório, marcada em amarelo.
6. A médica consegue acompanhar a alteração no desktop, inclusive enquanto ela ainda está provisória.
7. A médica revisa a sugestão e confirma, edita ou rejeita.
8. O processo se repete para as demais estruturas.
9. As alterações e seus estados são sincronizados entre desktop e mobile, respeitando as mesmas regras funcionais.
10. A médica revisa o laudo completo e confirma o exame.
11. Se necessário, a médica revisa e confirma o laudo pelo celular, com sincronização e controle de versões.
12. Após a confirmação final, a médica solicita a impressão.
13. O sistema imprime o laudo no mesmo modelo e formato utilizado no aplicativo desktop, sem numeração organizacional, marcações amarelas ou elementos da interface.

## 23. Resultado esperado

Marina deve tornar a elaboração e a revisão dos laudos mais rápidas, organizadas e simples, permitindo que a médica trabalhe por voz ou texto, aproveite os modelos existentes, corrija erros e mantenha controle total sobre o conteúdo final.

O aplicativo desktop e o mobile devem oferecer uma experiência consistente, seguindo as mesmas regras funcionais já validadas no desktop. A médica deve conseguir acompanhar as alterações de Marina em ambos, inclusive as provisórias.

A médica permanece responsável pela revisão, confirmação e finalização do laudo. Marina apenas auxilia na elaboração e na organização do trabalho.

## 24. Orientação para o desenvolvimento

Antes de iniciar a implementação, analisar a arquitetura atual do sistema, os modelos de laudo, os recursos de voz, a base de conhecimento, o fluxo de confirmação, a impressão e a sincronização mobile.

A implementação deve priorizar a integração com os recursos existentes, evitando reconstruir funcionalidades que já estejam disponíveis.

As regras funcionais já validadas no aplicativo desktop devem ser consideradas a referência para o mobile. A impressão deve utilizar o mesmo modelo e formato do desktop, e as alterações provisórias realizadas por Marina devem permanecer visíveis e sincronizadas entre os aplicativos.

As alterações devem ser realizadas de forma incremental, preservando o funcionamento atual do sistema e garantindo que a numeração organizacional seja exclusivamente visual e nunca faça parte do laudo impresso ou definitivo.

---

## Mapa: especificação → protótipo (07/12/2026)

| Seção | Onde está no protótipo | Situação |
|---|---|---|
| §2 Modelos existentes | `motor.js` usa os 43 modelos da V005 | pronto |
| §3 Estruturas numeradas | números discretos nas estruturas **e nas linhas** (só tela); "vai para a estrutura 2", "tira a linha 5" | pronto |
| §4 Comandos de voz/texto | `kit.js` → `comandosEspec`, `linhaCmd`, `processar` | pronto |
| §5 Base de conhecimento | banco da Dra. (frases, conclusões, apelidos); nunca inventa achado | pronto |
| §6 Gerar/inserir descrição | "quero adicionar uma descrição ao fígado" + ditado livre (fora do banco, do jeito que a Dra. falou) | pronto |
| §7 Incluir estrutura | "adiciona a estrutura apêndice" (no lugar do modelo, campo vazio, provisória) | pronto |
| §8 Contexto | exame, estrutura selecionada, sugestões pendentes, última sugestão | pronto |
| §9 Provisório amarelo | confirmar / editar / rejeitar por clique ou voz; cada cartão tem número de linha: "confirmar linha 3", "rejeitar linhas 3 e 7" | pronto |
| §10 Acompanhar no desktop | sugestões aparecem na hora (no sistema: `marina_propostas` + NOTIFY) | pronto (protótipo) |
| §11 Mesmas regras PC/celular | tudo no `kit.js`, usado pelas duas telas | pronto |
| §12 Desfazer/restaurar | "desfazer a última alteração", "restaura o fígado" | pronto |
| §13 Histórico | `marina_historico` (V013) e "mostra o histórico" | pronto |
| §14 Aprendizado só do aprovado | `revisar` roda ao confirmar o exame | pronto |
| §15 IA principal + OmniRoute | — | **aguarda decisão** (qual modelo; quais provedores podem receber dados de saúde) |
| §16 Robô discreto no canto | modo canto (canto superior direito) | pronto |
| §17 Revisão por estrutura e confirmação final | "confirmar revisão da estrutura 3", "confirmar todas as revisões"; "confirmar laudo" → a Marina pergunta e só confirma no "sim" da Dra. (ou botão "Confirmar exame"); nunca com sugestão pendente | pronto |
| §18 Celular + conflito de versões | celular com 3 abas: Marina (tela cheia, mãos livres), Laudo (laudo completo numerado, amarelo com Confirmar/Editar/Rejeitar, Marcar revisada, Confirmar exame; Marina no canto) e Histórico; o PC aplica; conflito não sobrescreve | pronto (protótipo) |
| §19 Impressão | "imprimir o laudo (na impressora da recepção)" → pergunta antes; só após confirmar; estados (solicitado → enviado à impressora, nunca "impresso"); impressoras da rede; sem números/amarelo/robô | pronto |
| §20 Agenda interna | comandos de agenda; nada para paciente | pronto |
| §21 Segurança e auditoria | histórico, permissões `marina_usar`, nada se apaga | rascunho V013 |

Teste automático: `node docs/marina/testes/especificacao.js` (96 cenários).
