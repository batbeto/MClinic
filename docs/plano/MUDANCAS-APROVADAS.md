# Mudanças aprovadas no protótipo, a levar para o app (22/12/2026)

Referência visual e de comportamento: `docs/prototipo-v2/` (protótipo aprovado mais recente). `docs/prototipo/` é a versão anterior.
Regra: nenhuma função que o app já tem pode sumir.

## Marina só no celular (feito; pacote3)
O programa do computador não tem Marina: sem ícone, canto, microfone nem voz. A tela e o comportamento do celular continuam como no protótipo. O que ela sugere pelo celular aparece em amarelo na tela Laudos, para a Doutora decidir.

## Fase 1 — Entrega (feita; pacote2)
Para entregar / Entregues, entrega em mãos registrada, resultado só sai por clique, recepção não vê "Em andamento" nem edita laudo, nome MClinic.

## Fase 2 — Login
Visual novo; a logomarca do cliente aparece como partículas se montando; segue a cor escolhida pela clínica; respeita "reduzir movimento".
Sem logout por inatividade. Nunca mostrar IP.

## Fase 3 — Tela do laudo
- Visual de folha, pouco burocrático; um botão principal por momento.
- Menu da estrutura sem "Mover" (arrastar continua). Linhas se arrastam pelo número e NUNCA trocam de estrutura.
- Uma só caixa de digitação com autocompletar; frase que não existe pode ser gravada como nova. `_` vira campo de valor.
- "+ linha" e editar (✎) fáceis em cada linha e estrutura.
- Estrutura: criar (consultando as que já existem), renomear, tirar (com confirmação) e desfazer.
- Prévia em janela (modal), com a conclusão.
- Só 3 situações: Em andamento, Para entregar, Entregue.
- Conferência antes de assinar continua.

## Fase 4 — Agenda
Manter tudo o que já existe. Arrastar horários (trocar dois pacientes, com confirmação). URGÊNCIA. Hora em que o paciente chegou e aviso de quem está esperando.

## Fase 5 — Permissões e menus
Área de permissões em Ajustes: criar perfis e definir o que cada perfil pode (só o administrador). Menus que abrem e fecham.

## Fase 6 — Celular e Marina
Tela do celular organizada (Marina, agenda, laudo), Marina só ouve ao apertar para falar, botão com microfone e partículas, comandos de voz para a agenda com opção manual, "Revisar" vira "CONCLUIR" piscando quando tudo está revisado.

## Correções achadas nas auditorias (22/12, leitura de código)
Fase 1: recepção lê texto de laudo não assinado pela tela do paciente; o banco não separa leitura/escrita de laudo por perfil; falha parcial no envio marca tudo como entregue; link antigo é reaproveitado após reabrir; "Tentar de novo" reenvia laudo sem confirmação.
Tela do laudo: o ✎ apaga os campos de valor; confirmação feita no celular faz o PC perder o que está digitando; trocar a frase não atualiza a sugestão de conclusão; o que se digita durante a gravação de um botão pode ser sobrescrito.

Corrigido no pacote 4: leitura de laudo não assinado pelo app, envio parcial, link antigo, reenvio e entrega em mãos. Falta a separação no próprio banco (precisa de migração).

## Fora do escopo por enquanto
Página de imagens (entrega só impressa), comercialização para outras clínicas (ver docs/PRODUTO.md).
