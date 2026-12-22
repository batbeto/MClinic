# Econcenter — como continuar em qualquer conta do Claude

Este pacote leva tudo o que o Claude precisa para continuar o Econcenter sem esta conversa: quem é você e como você trabalha, as regras do projeto, de segurança e de auditoria, as skills, o estado atual e os próximos passos. Atualizado em 17/12/2026.

## 1. Como usar na outra conta (5 passos)

1. **Skills.** Na outra conta, adicione cada arquivo `.skill` deste pacote, se a sua organização permitir:
   - `modo-spacex`
   - `seguro`
   - `biblioteca-central`
   - `ponytail`
   - **`econcenter-regras-ATUALIZADA`** (use esta, não a original: a original ainda descreve a identidade antiga, de antes da V017)
2. **Pasta do PC.** No app desktop do Claude, use "+ → Add folder" e conecte `C:\Users\Adalberto\Projects`. Ali estão o repositório (`econcenter`), os `.bat`, a `biblioteca` e as provas de ataque (`econcenter-poc`).
3. **GitHub.** Dê acesso ao repositório `batbeto/MClinic` (privado) à outra conta. Os ramos `marina/desenvolvimento` e `main` andam juntos.
4. **Primeira mensagem na conta nova:** anexe este arquivo e diga "leia o LEIA-PRIMEIRO e continue do próximo passo". A pasta `docs/` deste pacote tem as auditorias e as regras completas. Elas também estão em `docs/` do repositório.
5. **Dossiê (documento com abas).** O link só abre na conta original. Para levar, compartilhe o documento com a outra conta, ou exporte para Word pelo menu do documento.

## 2. Quem pede e como trabalhar

- **Idioma e tom:** sempre em português do Brasil, frases curtas, sem jargão para a cliente.
- **MODO SPACEX (skill `modo-spacex`):** em todo pedido para criar ou melhorar algo, sete passos:
  1. objetivo + 3 suposições;
  2. atacar a premissa;
  3. meta 10×;
  4. entregar;
  5. conferência sim/não;
  6. "o que não cumpri" (nunca pular em silêncio);
  7. prompt de juiz hostil para outra IA.

  Pergunta rápida = resposta direta, sem os passos.
- **Ações sem volta** (mandar mensagem, passar preço, dar desconto, cobrar, apagar, pagar): nunca fazer sozinho; sempre mostrar antes.
- **Senhas:** nunca pedir nem guardar senha de ninguém. As senhas do GitHub e do postgres são digitadas só pelo Adalberto, na janela do `.bat`.
- **Envio ao GitHub:** autorização geral para "fazer todas as fases e dar push depois de cada fase terminada". Fora disso, nada de commit ou push sem pedido.
- **Biblioteca central** (`C:\Users\Adalberto\Projects\biblioteca`, skill `biblioteca-central`):
  - antes de desenvolver, procurar no catálogo;
  - nada entra na biblioteca sem aprovação.
- **Segurança de app** (skill `seguro`): os 27 pontos ao criar qualquer app e antes de publicar.
- **Restrições fixas:**
  - nada de finanças nem de pacientes na base de conhecimento;
  - nunca mostrar IP na tela;
  - as ferramentas remotas não escrevem em `.github` (não contornar);
  - regra da cliente: **sem saída por inatividade**.

## 3. O projeto em uma página

- **O que é:** sistema de gestão e laudos de clínica de ultrassom em Caicó/RN.
- **Equipe da clínica:** Dra. Creuzelina (dona e administradora), médica, recepção e auxiliar de laudo.
- **Tecnologia:** C# .NET 10, WPF + Blazor Hybrid; PostgreSQL 16 no servidor da clínica; Android leve; voz "Marina"; serviço na nuvem para o link do paciente e o WhatsApp.
- **Protótipo aprovado:** `docs/prototipo/*.dc.html`. O layout é verde, e a cliente pode escolher a cor.
- **Regras de dados** (skill `econcenter-regras`):
  - nada se apaga (desativar);
  - IDs a partir de 0;
  - códigos PREFIXO-000000;
  - trava otimista;
  - mudança de estrutura só por migração nova `V0NN__*.sql`, subindo `BancoEconcenter.VersaoEsperada`.
- **Estado do banco:** versão 22; 374 testes.

## 4. Como uma entrega chega ao GitHub (fluxo do `.bat`)

1. Confira se os arquivos do PC estão iguais à última versão conhecida (copie e compare antes de sobrescrever).
2. Grave os arquivos alterados no PC, mantendo CRLF nos arquivos que já eram CRLF (arquivo novo = CRLF).
3. Escreva `C:\Users\Adalberto\Projects\faseN-vNNN.bat` (copie o último como modelo) e `COMMIT-*.txt`. O `.bat`:
   - roda `tools\implantar-dev.ps1`, onde o Adalberto digita a senha do postgres;
   - compila com `-nodeReuse:false`;
   - roda os testes do `.csproj` com `--no-build` e **exige "Ignorado: 0"**;
   - roda os testes do kit da Marina (node);
   - faz `git add` só dos caminhos certos e `commit -F`;
   - faz push de `marina/desenvolvimento` e avança `main` (fast-forward) com push.
4. O Adalberto dá dois cliques no `.bat` (ou o Claude, pelo Explorador, se tiver acesso de clique). Depois leia o `.log` ao lado.
5. **Desktop (WPF) e Implantador não compilam no Linux.** O que mexer neles só se confirma pelo log do `.bat`.

**Banco de testes na nuvem (para rodar os testes sem o PC):**
- PostgreSQL 16 local;
- os pacotes NuGet copiados de `~/.nuget/packages` do PC;
- uma ferramenta que recria `econcenter_teste` com `Migrador.AtualizarAsync` + `AplicarPapeisAsync` + `TlsServidor.AplicarAsync`;
- os testes com:
  ```
  ECON_TESTE_CS="Host=localhost;...;Username=econcenter_app;...;SSL Mode=VerifyFull;Root Certificate=<ca>"
  ECON_TESTE_SOCKET=/tmp
  ```

## 5. Regras de auditoria (como fazemos)

1. **Rodadas de auditoria hostil:** um auditor (outra IA ou o próprio Claude, declarando que é o autor) recebe um pacote com:
   - tabela "achado → correção → teste";
   - limites declarados;
   - arquivos completos;
   - prompt pedindo P0–P3, SQL ou passos exatos, notas por critério e veredito.
2. **Separar sempre:** pronto e testado × existe no código mas não está em uso × só plano. Plano não conta como mitigação. O texto para mandar a outra IA é `docs/CONTEXTO-AUDITORIA.md`.
3. **Toda alegação é reproduzida antes de ser aceita ou refutada:**
   - teste C# rodando como `econcenter_app` contra PostgreSQL 16 real;
   - prova independente em Python (`h.py` + `poc.py`), que implementa o protocolo sem usar o código do projeto.
4. **Nenhuma correção é dada como feita sem teste de regressão.** Testes que só cobrem o caminho feliz não contam.
5. **Notas e vereditos anteriores** estão no dossiê, aba Auditorias, e em `docs/CONTINUAR-SEGURANCA.md`.
6. **Usabilidade:** a inspeção do código vale como triagem. O portão real é o teste com as 4 pessoas, 5 tarefas cronometradas e erros plantados (homônimo, lado trocado, número trocado).

## 6. Regras de segurança (resumo; completo em `docs/CONTINUAR-SEGURANCA.md`)

- **Identidade:** só por `econ.usuario_atual()`, com sessão provada:
  - login por desafio e resposta;
  - credencial do computador em DPAPI;
  - marca de ligação por conexão.
- **RLS:** em todas as tabelas. Tabela nova precisa de RLS + política na própria migração.
- **Funções privilegiadas:** `SET search_path`, conferir quem pede e entrar na lista fechada de `papeis_e_permissoes.sql`.
- **Gravações sensíveis:** só por função do banco.
- **TLS VerifyFull obrigatório** (`servidor-ca.crt`).
- **Cópia de segurança:** papel só de leitura `econcenter_copia`.

## 7. Estado em 17/12/2026 e próximos passos

1. **Pendente:** rodar `C:\Users\Adalberto\Projects\fase1-v022.bat`. Ele envia V020 + V021 + V022 e os documentos. Se o build do Desktop ou do Implantador falhar, corrija pelo `fase1-v022.log`.
2. **Mandar ao auditor independente:** `Econcenter-auditoria-V022.md`, `Econcenter-testes-V022.txt` e `poc.py`/`h.py`.
3. **Começar a onda 1 do plano unificado** (dossiê, aba Plano unificado; repositório, `docs/AVALIACAO-USABILIDADE.md`):
   1. Confirmar o destinatário antes de enviar; mensagem automática de resultado desligada por padrão.
   2. "Conferir antes de assinar", ligando `ConferenciaLaudo` e `TermosCriticos` (já existem no Core e não estão em nenhuma tela); assinar separado de enviar.
   3. Data de nascimento e idade em toda escolha de paciente + aviso de `NomesParecidos`; faixa fixa no laudo.
   4. "Confirmar todas" da Marina com números e lado em destaque; com medida ou lateralidade, confirmação uma a uma.
4. **Depois:** ondas 2 a 5 (teclado e perda de dados → carga na tela → regulatório e operação → validação de 30 dias / 300 laudos).

**Decisões em aberto da cliente:**
- certificado digital ICP-Brasil (VIDaaS ou BirdID) ou só papel;
- bloqueio de tela;
- envio automático do resultado;
- quem junta cadastros duplicados.

## 8. Conteúdo deste pacote

| Arquivo | O que é |
|---|---|
| `LEIA-PRIMEIRO.md` | Este guia |
| `skills-originais/*.skill` | As skills como estão nesta conta (modo-spacex, seguro, biblioteca-central, ponytail, econcenter-regras original) |
| `econcenter-regras-ATUALIZADA.skill` | Regras do projeto com identidade, RLS, TLS e saída do laudo atualizados |
| `docs/` | Plano unificado, auditorias (usabilidade, segurança V020–V022), onde paramos, implantação V022, contexto para auditores, ficha técnica |
| `provas-de-ataque/` | `h.py`, `poc.py` e o último resultado (21 de 21 bloqueados) |
