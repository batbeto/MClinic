# Econcenter — contexto para auditoria hostil (corrigido para o que existe no código em 17/12/2026)

**Use este texto no lugar do contexto anterior.** O contexto anterior descrevia como prontas várias coisas que ainda são planos. Um auditor que parte dele avalia um sistema que não existe.

## O sistema

- **Para quem:** clínica de ultrassom pequena (Caicó/RN) com 4 usuários: dona e administradora, médica, recepção e auxiliar de laudo.
- **Arquitetura:**
  - um servidor PostgreSQL 16 na clínica;
  - app desktop C# .NET 10 (WPF + Blazor Hybrid) em cada computador;
  - app Android leve, que conversa com uma ponte no PC da médica, sem acesso direto ao banco;
  - assistente de voz "Marina";
  - serviço na nuvem só para o link do paciente e os webhooks do WhatsApp.
- **Fluxo coberto:** cadastro do paciente → agenda → atendimento e exames → laudo (estruturas Normal/Alterado, frases da médica) → pronto → enviado à médica → assinado → PDF → entrega (link ou WhatsApp, PDF guardado com SHA-256).

## Situação real de cada item

| Item | Situação | Onde |
|---|---|---|
| Chaves estrangeiras compostas paciente → atendimento → exame → laudo | **Pronto** (V014) | `database/migrations/V014` |
| Ciclo do laudo no banco (rascunho → pronto → enviado → assinado → entregue), conteúdo travado fora do rascunho, identidade do laudo travada, transições só por função com permissão e motivo, histórico só de inclusão | **Pronto** (V014–V016) | `econ.laudo_mudar_situacao`, `laudo_transicoes` |
| Assinatura, emissão e entrega como **estados independentes**, com "assinatura invalidada" | **Planejado** (Parte C) | ROADMAP |
| Assinatura PAdES ICP-Brasil (certificado em nuvem VIDaaS/BirdID) | **Código pronto, não em uso:** ainda não foi decidido o certificado da médica; hoje vale a assinatura à mão no papel | `Dados/Assinatura/AssinadorPades.cs` |
| Identidade e acesso: login por desafio e resposta, credencial por computador, RLS por sessão provada, TLS VerifyFull, bloqueio por origem | **Pronto** (V017–V022); V022 aguardando auditor independente | `docs/CONTINUAR-SEGURANCA.md` |
| Auditoria das alterações (tabela `auditoria` por trigger, sem DELETE) | **Pronto** | V001 |
| Auditoria **encadeada por hash com âncora externa diária** | **Não existe** (proposta do plano "nota 9+") | — |
| Cópias de segurança | **Pronto:** `pg_dump` cifrado (AES-256-GCM), a cada 4 h, com alguém logado no computador das cópias; envio ao Google Drive opcional | `Dados/Backup/CopiaSeguranca.cs` |
| Replicação assíncrona + WAL com recuperação em 30 min | **Não existe** (proposta) | — |
| Marina: transcreve, preenche campos e insere frases da médica; não interpreta medidas nem sugere diagnóstico | **Declarado no desenho**; propostas da Marina só no rascunho e só confirmadas por pessoa. **A regra "não sugere diagnóstico" ainda não foi auditada** | `Dados/Marina` |
| Homônimos, faixa fixa do paciente, checklist antes de assinar, prévia do PDF | **Parcial** (`NomesParecidos` e `ConferenciaLaudo` no Core; telas pendentes) | Parte B; `docs/AVALIACAO-USABILIDADE.md` |
| Validação clínica: 30 dias e 300 laudos em paralelo supervisionado | **Planejado, não começou** | — |
| LGPD (consentimento, retenção, pedido do titular) e enquadramento na Anvisa RDC 657/2022 (software como dispositivo médico) | **Não avaliado formalmente** | — |

## O que pedir ao auditor

Objetivo: dizer se o sistema, **como está**, impede que um laudo errado, inconsistente, assinado indevidamente ou entregue à pessoa errada chegue ao paciente.

1. Separe três coisas:
   - o que está pronto e testado;
   - o que existe no código mas não está em uso;
   - o que é só plano.
2. Itens planejados contam como **ausentes**, não como mitigação.
3. Considere a LGPD, a Resolução CFM 2.299/2021 (documento médico digital exige ICP-Brasil; o laudo impresso com assinatura à mão continua valendo) e a Anvisa RDC 657/2022 (diga se o sistema se enquadra como software dispositivo médico e qual classe, com justificativa).
4. Para cada achado, informe:
   - severidade P0–P3 (P0 = pode chegar laudo errado ao paciente);
   - cenário real;
   - onde está no código, se houver;
   - correção;
   - teste ou evidência que provaria a correção.
5. Dê nota de 0 a 10 para:
   - segurança do paciente;
   - integridade do laudo;
   - prevenção de erro clínico;
   - conformidade regulatória;
   - resiliência operacional;
   - maturidade do software.
6. Veredito: APTO PARA VALIDAÇÃO CLÍNICA SUPERVISIONADA, APTO COM RESSALVAS ou NÃO APTO.
