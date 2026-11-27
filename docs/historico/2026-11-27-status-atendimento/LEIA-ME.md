# Status do atendimento, formas de pagamento e Recebido (aprovado pela cliente em 27/11/2026)

## Status
- **Confirmação** (recepção, à mão): Agendado · Confirmado · Sem resposta · Cancelado
- **Atendimento:** Aguardando · Atendendo · Laudo · Finalizou
- Na Agenda, o chip de status abre os dois grupos. Cada mudança entra no histórico e pode ser desfeita.
- **O status muda sozinho com o trabalho da profissional (só para a frente):**
  - abrir o paciente na tela de Laudos (ou criar o laudo) → Atendendo
  - enviar os laudos para a médica assinar (laudo pronto / com a médica) → Laudo
  - todos os exames do atendimento assinados → Finalizou
- A fila "A laudar hoje" mostra quem está em Aguardando, Atendendo, Laudo ou Finalizou. Não há cópia entre telas: é a mesma linha do banco.
- O Início e os Laudos atualizam sozinhos pelo aviso `econ_mudancas` (LISTEN/NOTIFY).

## Formas de pagamento
- Configurações › Formas de pagamento: adicionar, editar, ativar/desativar, mudar a ordem, remover (com Desfazer).
- Remover = `ativo false`; Desativar = `disponivel false` (some da Agenda). Nada é apagado.
- Permissão nova: `cfg_pagto` (só Administrador por padrão).

## Pagamento e Recebido
- Na Agenda, atendimento particular tem "Registrar pagamento" (forma + valor, já preenchido com o total dos exames). Também dá para desfazer.
- Convênio não tem esse botão: é cobrado depois.
- **Recebido hoje = só atendimentos Finalizou e pagos.** Pago e ainda não finalizado aparece como aviso no cartão.
- A receita do Financeiro também passa a contar só atendimentos Finalizou.

## Banco: V007__status_atendimento.sql (testada sobre V001–V006)
- Converte status antigos: presente→aguardando, em_exame→atendendo, aguardando_laudo→laudo, concluido→finalizado.
- Novas colunas em atendimentos: `status_em`, `status_por`, `status_automatico`.
- `econ.atendimento_avancar(id, novo)` só avança. Gatilho em `laudos` chama essa função.
- Novas tabelas: `formas_pagamento` (FP-), `atendimento_pagamentos` (PG-), com os gatilhos padrão (sem DELETE, auditoria, versão da linha, notificar).
- Novas views/funções: `vw_recebido_itens`, `vw_pago_nao_finalizado`, `recebido_por_forma(de, ate)`. `vw_receita_itens` passa a contar só finalizado.
