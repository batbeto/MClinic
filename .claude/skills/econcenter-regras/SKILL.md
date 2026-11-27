---
name: econcenter-regras
description: Regras de negócio, banco e telas do sistema Econcenter (clínica de ultrassom, C# .NET 10 + WPF/Blazor Hybrid + PostgreSQL). Use antes de criar ou alterar qualquer tela, tabela, migração, consulta, instalador ou integração deste projeto.
---

# Econcenter — regras do projeto

Sistema de gestão da Econcenter, uma clínica de ultrassom em Caicó/RN. A equipe tem a dona (Creuzelina, administradora), uma médica, uma recepcionista e uma auxiliar de laudo. O protótipo aprovado pela cliente está em `docs/prototipo/*.dc.html` e é a **referência visual e de comportamento** de cada tela. Quando houver dúvida, siga o protótipo.

## Stack (aprovada — não trocar)
- C# / .NET 10 LTS. App desktop em WPF + Blazor Hybrid (`BlazorWebView`); as telas são componentes `.razor`.
- PostgreSQL 16+ no computador SERVIDOR da clínica, um banco só, acessado por vários computadores via rede local.
- Npgsql (+ EF Core opcional para consultas de tela). Laudo em PDF com QuestPDF. Imagens DICOM com fo-dicom.
- Serviço na nuvem (ASP.NET Core) apenas para o link do paciente e os webhooks do WhatsApp.
- Instaladores: Implantador do Banco (só no servidor) e Instalador do Cliente (cada computador), em Inno Setup.

## Regras de dados (invioláveis)
1. **Nada é apagado.** Nunca use DELETE ou TRUNCATE; o banco bloqueia os dois por trigger e por permissão. "Excluir" na tela significa **Desativar** (`ativo = false`), e todo cadastro tem botão Desativar/Ativar. As listas mostram só os ativos, com a opção "mostrar desativados".
2. **IDs começam em 0** e sobem de 1 em 1, vindos de uma `SEQUENCE ... START WITH 0 MINVALUE 0`. Se uma gravação falhar, aquele número é pulado; isso é normal no PostgreSQL. Evite `ON CONFLICT` em INSERT, porque também pula números: faça primeiro o UPDATE e só insira se ele não achar a linha.
3. **Código único legível** em coluna gerada pelo banco: `PREFIXO-000000`. Os prefixos são PAC (paciente), EX (exame), AT (atendimento), AT-000000-n (exame dentro do atendimento), LD (laudo), MED (médico), CV (convênio), GP (guia), LT (lote), REC (recebimento), DSP (despesa), USR (usuário), NF (nota fiscal), IMG (imagem), PRF (perfil) e EST (estação). A busca aceita o código digitado de vários jeitos (`Codigos.TentarLer`).
4. Toda tabela de cadastro tem as colunas `ativo, criado_em, criado_por, atualizado_em, atualizado_por, desativado_em, desativado_por, versao_linha`. Quem preenche é o trigger `tg_controle_linha`, não o app.
5. **Quem fez:** ao abrir cada conexão, o app executa `set_config('econ.usuario_id', ...)` e `set_config('econ.estacao', ...)`. Isso já está em `BancoEconcenter.AbrirAsync`; sempre abra conexões por ele.
6. **Trava otimista:** todo UPDATE vindo de tela leva `WHERE id = @id AND versao_linha = @versao`. Se afetar 0 linhas, lance `ConflitoEdicaoException` e mostre "Este cadastro foi alterado em outro computador", recarregando a tela.
7. Chaves estrangeiras sempre com `ON DELETE RESTRICT`. Valores em dinheiro são `numeric(12,2)` e datas são `timestamptz`.
8. **Mudança de estrutura** só por um novo arquivo `database/migrations/V00N__descricao.sql`. Nunca edite uma migração já aplicada. A cada migração nova, suba `BancoEconcenter.VersaoEsperada` e inclua no fim do script `INSERT INTO versao_banco`. A tabela nova recebe os triggers automaticamente se o script repetir o bloco `DO $$` de triggers do V001, adaptado para as tabelas novas.
9. Dados iniciais vêm de `tools/gerar_v002.py`. Para mudar os dados iniciais, crie uma migração nova; não altere a V002.
10. Tempo real: os triggers `tg_95_notificar` fazem NOTIFY no canal `econ_mudancas`, e a tela escuta com `EscutaMudancas` e recarrega.

## Multi-computador e conexão
- Cada computador tem `C:\ProgramData\Econcenter\config.ini`, com as seções `[Servidor]` (Nome, Porta, Banco, Usuario, Senha, SSL), `[Estacao]` Nome, `[Arquivos]` Pasta e `[Tecnico]` SenhaHash.
- A senha vem como `texto:` na instalação. No primeiro uso o app cifra com DPAPI, regrava como `dpapi:` e nunca a mostra.
- **Nunca mostre IP** na interface, só o nome do computador (SERVIDOR, RECEPCAO-01).
- O login mostra só usuário e senha. Se a conexão falhar, a mensagem é "Não foi possível conectar ao servidor. Avise o administrador." Os 5 passos do teste e os códigos (ERRO-CFG-01/02, ERRO-REDE-01, ERRO-BD-02..05) aparecem **só** em "▸ Mais informações".
- O administrador corrige a conexão pela senha técnica (hash em `[Tecnico]`) ou em Configurações → Conexão com o banco.
- **Sem logout por inatividade.** O usuário sai fechando no X do Windows, e a sessão é encerrada no banco.
- O usuário do app no banco é `econcenter_app`, sem permissão de DELETE nem de DDL. Só o Implantador usa o superusuário.
- Os PDFs dos laudos ficam em `\\SERVIDOR\Econcenter` e são espelhados no Google Drive pelo Drive for desktop. No banco vai só o caminho relativo.
- **Sem imagens no sistema** (decisão de 26/11/2026): as imagens são impressas direto pelo aparelho. A tabela `imagens` continua no banco, sem uso, e `configuracoes.imagens.habilitadas = false`. Não criar telas nem opções de imagem/vídeo.

## Usuários e permissões
- Perfis: Administrador (id 0, fixo, tudo), Médica, Recepção, Auxiliar de laudo, e outros que o administrador criar.
- As 26 chaves de permissão em uso estão em `Core/Dominio/Permissoes.cs` e na tabela `permissoes` (só as com `ativo = true`; `fin_nf` ficou inativa na V004; `cfg_pagto` entrou na V007; `wa_atender` na V010). Itens de menu e botões sem permissão **somem**; não ficam desabilitados.
- Só o Administrador gerencia usuários (`cfg_users`). As senhas usam PBKDF2 (`HashSenha`). Após 5 erros a conta fica bloqueada por 15 minutos.

## Regras das telas (do protótipo aprovado)
- **Status do atendimento** (V007, aprovado em 27/11/2026; constantes em `StatusAtendimento`):
  - Confirmação (recepção, à mão): `agendado` Agendado · `confirmado` Confirmado · `sem_resposta` Sem resposta · `cancelado` Cancelado.
  - Atendimento: `aguardando` Aguardando · `atendendo` Atendendo · `laudo` Laudo · `finalizado` Finalizou. (`faltou` continua aceito.) Os nomes antigos (presente, em_exame, aguardando_laudo, concluido) não existem mais.
  - Na Agenda o chip de status abre os dois grupos; cada mudança entra no histórico e pode ser desfeita.
  - Anda sozinho, **só para a frente**, por `econ.atendimento_avancar(id, novo)`: botão "Começar atendimento" em Laudos → Atendendo (abrir o paciente só mostra o resumo; Desfazer volta para Aguardando com a hora da chegada); laudo pronto/com a médica → Laudo; todos os exames assinados → Finalizou (gatilho em `laudos`).
  - A fila "A laudar hoje" mostra Aguardando, Atendendo e Laudo (mesma linha do banco da Agenda). Finalizou sai da fila e fica em "Finalizados hoje ▸" para rever; retificar um assinado (`ld_retificar`) guarda o texto assinado em `laudo_versoes` e volta o atendimento para Laudo até assinar de novo. Laudo de outro dia: Paciente › laudo guardado › "Abrir em Laudos" (`laudos?atendimento=ID`).
- **Formas de pagamento** (`formas_pagamento`, FP-): Configurações › Formas de pagamento, permissão `cfg_pagto`. Remover = `ativo false`; Desativar = `disponivel false` (some da Agenda).
- **Pagamento e Recebido:** na Agenda, atendimento particular tem "Registrar pagamento" (forma + valor, já com o total) e "Desfazer pagamento" (`atendimento_pagamentos`, PG-; desfazer = `ativo false`). Convênio não tem: é cobrado depois. **Recebido hoje = só atendimentos Finalizou e pagos** (`econ.recebido_por_forma(de, ate)`); pago e ainda não finalizado aparece como aviso (`vw_pago_nao_finalizado`). A receita do Financeiro também conta só Finalizou.
- **Início e Laudos** atualizam sozinhos pelo aviso `econ_mudancas` (`TempoReal` + `PaginaBase.OuvirTempoReal`).
- **Agenda:** slots de 20 minutos, mas a duração é só **estimativa** e nunca bloqueia; dá para marcar várias pessoas no mesmo horário ("+ Marcar mais alguém às HH:MM").
  - Botão "+ Urgência" em vermelho; o cartão de urgência usa fundo #FFF1F0, borda #E59A92 e selo URGÊNCIA.
  - Funciona aos fins de semana.
  - Lápis edita. Lixeira pede confirmação na própria linha, vira status Cancelado e oferece **Desfazer**.
  - "+ Outro exame (digitar)" cria um exame avulso sem cadastro prévio.
  - A lista de pacientes está sempre visível; ao salvar, o formulário volta limpo. Paciente novo ganha cadastro automático com PAC.
  - Pagamento particular ou convênio (carteirinha, senha) e médico que encaminhou.
- **Exames** (3 abas, protótipo `Exames.dc.html`): "Exames e modelos" (lista com as etiquetas dos modelos, ★ = padrão; Editar abre em pop-up, nunca sozinho), "Estruturas e palavras-chave" (catálogo compartilhado) e "Conclusões" (biblioteca da médica). Tudo o que é salvo em Exames vale na hora no Laudo: `LaudoModelosRepositorio` lê sempre o estado atual e, ao salvar, o app faz `pg_notify` em `econ_mudancas`.
- **Laudo estruturado** (V004/V005):
  - Cada exame tem **modelos** (`exame_modelos`, exatamente um padrão entre os ativos) com título impresso, técnica, conclusão normal e rodapé. O seletor "Modelo do laudo" lista os ativos, padrão primeiro, depois `ordem`. Rascunho cujo modelo foi desativado continua com o que tinha.
  - **Estruturas** vêm do catálogo `estruturas` (renomear muda em todos os exames). Cada estrutura do modelo tem **linhas** (`modelo_linhas`): `impressa_padrao = false` = linha opcional (vem desmarcada no laudo); `revisar` = importada com "a/b/c".
  - **Palavras-chave** = `estrutura_frases`. A mesma frase aparece em outras estruturas por **vínculo** (`estrutura_frase_vinculos`, sem copiar: editar muda em todas); o app lê `vw_frases_da_estrutura`. Remover/desvincular = `ativo = false`.
  - **Conclusões** = `conclusoes_modelo`: gerais (`exame_id` vazio) ou de um exame; máx. 600 caracteres; sem texto repetido; normalizadas ao salvar.
  - **Campos** no texto: `{c1}`, `{c2}`… descritos no jsonb `campos` (número com unidade, texto curto, escolha com opções e padrão). Núcleo em `Core/Laudo`: `CampoLaudo`, `TextoLaudo` (Preencher, ContarVazios, InserirCampo, Normalizar), `MontadorLaudo`, `EstimadorPagina`.
  - No laudo emitido (`laudo_linhas`): linha desligada só na impressão (`impressa = false`); incluída por engano (`removida = true`) some da tela e da impressão; considerações em qualquer posição (início, dentro da estrutura, antes da conclusão, fim).
  - Texto digitado é **normalizado** (espaços, primeira maiúscula, ponto final; palavra com mais de 40 caracteres é quebrada; na tela `overflow-wrap: anywhere`). Considerações e linhas digitadas: máx. 600 caracteres com contador "N de 600". "Espaço na folha" mostra % e páginas (2 colunas quando há mais de 3 estruturas) e avisa ao passar de 1 página.
  - Cada vez que o laudo fica pronto, é assinado ou retificado, o texto vai para `laudo_versoes` (imutável: o app só insere) — é o que "Comparar com laudos anteriores" mostra (`vw_laudos_anteriores`, sem imagens).
- **Laudo:** a fila "Laudar hoje" é clicável e reordenável (‹ ›). Um paciente pode ter 3 ou 4 exames, um em cada aba, em qualquer ordem.
  - Cada estrutura vem do modelo escolhido; linhas e palavras-chave podem ser ligadas/desligadas e as considerações digitadas onde for preciso.
  - O laudo pode ser marcado "pronto" e depois "reaberto". Quando todos estiverem prontos, vão para a médica assinar.
  - "Comparar com exames anteriores" abre um pop-up.
  - Trava "em edição" entre computadores.
- **Impressão do laudo** (`LaudoPagina1.dc.html`): A4, **sem página de imagens**. Faixa fina na cor da clínica, logo (ou inicial), título do exame grande sem caixa alta + etiqueta "ULTRASSONOGRAFIA" + técnica, quadro de dados do paciente, estruturas com título pequeno na cor da clínica (2 colunas se forem mais de 3), conclusão em destaque com barra lateral, rodapé com código e página. Margens fixas; nenhuma frase cortada entre páginas; título de estrutura nunca sozinho no pé da página; "CONCLUSÃO" nunca separada do texto; da página 2 em diante cabeçalho curto (paciente, exame, "Continuação") e "Página X de Y"; quebra por caractere quando a palavra não cabe na coluna.
- **Configurações:** abas Clínica e profissional (com upload de logo e prévia do laudo), Aparência (cor do menu, que também vai para o laudo), Horário (grade semanal tipo Outlook), Exceções, Assinatura (admin) e Conexão com o banco (admin). Sem abas de Nota fiscal e de Imagens.
- **Marca genérica:** até a clínica configurar, aparece "Nome da Clínica" e um quadrado tracejado "LOGO". Nunca deixe "Econcenter" fixo na interface.
- **Financeiro:** só receita e quantidade de atendimentos/exames, com filtro de/até (padrão = mês atual); sem custo, lucro ou margem. Use `receita_resumo(de, ate)`, `receita_por_exame(de, ate)`, `vw_receita_por_dia` e `vw_receita_itens` (relatório detalhado do dia). Cancelado e faltou não contam; o dia é o de America/Fortaleza.
- **Despesas:** situação PAGO / EM ABERTO (o trigger preenche ou limpa `pago_em`), editar, "excluir" = desativar, com restaurar.
- **Médicos:** botão WhatsApp embaixo do telefone (nunca escondido atrás do painel lateral); ações da linha empilhadas.
- **Acessibilidade e usabilidade:** a recepcionista não é técnica. Use textos curtos em português, alvos de 44px, fonte Inter/Segoe, mensagens de erro que digam o que fazer e confirmação antes de ações sensíveis, sempre com Desfazer quando der.

## Fiscal e convênios
- **NFS-e fora do sistema:** a clínica emite a nota manualmente (decisão de 26/11/2026). A tabela `notas_fiscais` continua no banco, sem uso, e `configuracoes.nfse.habilitada = false`. Não criar telas, abas nem menções de nota fiscal.
- TUSS: 40901122 abdome total, 40901114 mamas e 40901300 transvaginal. Os demais ficam vazios até confirmar com o convênio.
- Guias TISS do tipo SP/SADT, agrupadas em lotes por convênio e competência, com controle de glosas.
- **Guia nasce da Agenda (V008):** uma guia por exame marcado por convênio (`econ.guias_sincronizar`, gatilhos em `atendimentos` e `atendimento_exames`). Caminho: pendente (aguardando autorização) → autorizada → realizada (sozinho ao Finalizou) → em_lote → enviada → paga / glosada / glosa_parcial → recurso. Cancelou/faltou tira a guia ainda aberta (ativo = false). Do lote em diante a Agenda não mexe. Lote por convênio + mês do atendimento; "Enviar" guarda o protocolo; o lote fica pago / pago_parcial sozinho (`LotesRepositorio.RecalcularAsync`).
- XML TISS (`Dados/Tiss/XmlTiss.cs`): conferir no validador da operadora antes do primeiro envio.

## Assinatura do laudo
- O CFM (Res. 2.299/2021) exige certificado ICP-Brasil para o documento médico digital. O recomendado é o certificado em nuvem (VIDaaS ou BirdID).
- A assinatura gov.br é "avançada" e só tem fluxo manual, porque a API dela não está liberada para sistemas privados.
- Assinatura é opcional; o laudo impresso com assinatura manual continua valendo.
- Implementado (V010, Fase 6): Configurações › Assinatura com ICP-Brasil em nuvem (`Dados/Assinatura/ClientePsc`, CPF + código do app) ou A1/A3 do Windows (`AssinadorCertificado`); o PDF é assinado em PAdES (`AssinadorPades`, atualização incremental) e **o arquivo assinado na pasta do servidor é o documento**: a entrega (link, WhatsApp, Drive) lê esse arquivo e nunca gera outro PDF para laudo `tipo_assinatura = 'icp_brasil'`.

## WhatsApp, nuvem e cópias (Fase 6)
- Tokens e chaves das integrações ficam em `econ.integracoes.segredo_cifrado` (AES-GCM, chave derivada da senha do `econcenter_app`); a tela nunca mostra o segredo, só "guardado · em branco mantém".
- Mensagens padronizadas (`modelos_mensagem`): variáveis automáticas `{paciente}`, `{data}`, `{hora}`, `{exames}`, `{preparo}`, `{clinica}`, `{endereco}`, `{link}`, `{codigo}`… e campos `{c1}`…`{cN}` digitados na hora do envio. Uma mensagem por envio automático (confirmacao, lembrete, resultado, falta).
- `mensagens` é a conversa (direcao saida/entrada). O Carteiro (todo computador, 30 s) usa `FOR UPDATE SKIP LOCKED`: nunca envia duas vezes. Resposta "1" confirma o atendimento; "2" marca pedido de remarcar.
- O banco nunca fica na internet: o serviço `Econcenter.Nuvem` recebe os webhooks e guarda o resultado publicado (só hash do token e do código de 6 números); o app busca os eventos por `/api/whatsapp/eventos`.
- Cópias do banco: pg_dump cifrado (.econbk, AES-256-GCM com a senha das cópias), só no computador escolhido; o banco em uso nunca fica dentro da pasta do Drive.

## Como trabalhar neste repositório
- Para compilar e testar: `dotnet build Econcenter.sln` e `dotnet test`. Os testes de regra ficam em `tests/Econcenter.Testes`.
- Para testar o banco do zero, rode o Implantador contra um PostgreSQL local: `dotnet run --project src/Econcenter.Implantador`.
- Toda tela nova: abra o `.dc.html` correspondente em `docs/prototipo/`, reproduza o layout e o comportamento, confira as permissões e escreva os testes das regras.
- Para SQL e índices, consulte a skill `supabase-postgres-best-practices`, mas **ignore** as partes de RLS e as específicas da Supabase. Este projeto controla acesso pelo app e pelo papel `econcenter_app`.
- Para telas Blazor, use `author-component`, `collect-user-input` e `coordinate-components`. Ignore as partes sobre render modes de servidor ou WebAssembly: aqui é Blazor Hybrid, tudo roda no processo do app.
