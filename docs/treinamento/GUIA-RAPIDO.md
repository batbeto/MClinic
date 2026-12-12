# Guia rápido da equipe

Uma página por função, para o treinamento e para consulta na primeira semana.
Entrar: usuário e senha. Sair: fechar no **X** do Windows (o sistema não desconecta sozinho).
Quase tudo tem **Desfazer** no aviso verde logo depois da ação.

## Recepção
- **Marcar**: Agenda → clique no horário → paciente (ou "+ Paciente novo") → exames → pagamento (particular ou convênio com carteirinha e senha) → Salvar. Pode marcar mais de uma pessoa no mesmo horário.
- **Urgência**: botão vermelho "+ Urgência".
- **Chegou**: no cartão do paciente, status → **Aguardando**. A médica vê na fila de Laudos.
- **Cancelar**: lixeira → confirmar. Dá para desfazer. Nada é apagado.
- **Receber**: "Registrar pagamento" → forma → valor. O selo mostra **Pago total** ou **Pago parcial · falta R$ …** ("Receber o resto").
- **WhatsApp**: menu WhatsApp → escolha a conversa → mensagem padronizada (preencha os campos {c1}, {c2}…) ou texto livre → Enviar. Conversa com "pediu para remarcar" = o paciente respondeu 2.
- **Convênio**: as guias nascem sozinhas ao marcar. Em Convênios → Guias: "Registrar senha" quando a operadora autorizar.

## Médica
- **Laudos**: clique no paciente da fila → "Começar atendimento" quando ele entrar na sala (Desfazer se foi sem querer).
- Um laudo por exame (abas). O sistema salva sozinho. Marque linhas, preencha os valores em laranja, escreva a conclusão.
- **Pronto** → **Enviar para a médica** → **Assinar** (à mão, ou com o certificado digital se estiver configurado).
- Depois de assinar: "Enviar link pelo WhatsApp" ou "Enviar PDF pelo WhatsApp".
- Errou num laudo já assinado? "Finalizados hoje ▸" → abra → "Reabrir para retificar". O texto antigo fica guardado.

### Marina (assistente por voz da médica)
- Fica no canto da tela Laudos. Chame: **"Marina, …"**. Para calar: **"pare"**. Desligar/ligar: botão ⏻ (vale só para você).
- Tudo o que você pede à Marina fica em **amarelo** até você confirmar (✓ Confirmar / × Rejeitar). Os botões + ✎ × entram direto.
- Ela fala curto e **não lê as frases do laudo sozinha**; para ouvir, peça: "lê a linha 3", "lê a conclusão", "como ficou?", "repete".
- Comandos mais usados:
  - Pacientes: "abre a Maria", "próximo exame", "próximo paciente".
  - Ditar: "fígado com esteatose leve", "rim direito 11 por 5", "na conclusão: …", "escreve: …" (texto livre só com "escreve").
  - Decidir: "confirma", "rejeita", "confirma a linha 4", "desfaz".
  - Laudo: "confirma o laudo" (só sem amarelo), "imprime", "imprime no PC" (pelo celular), "PDF".
- A voz é a **Dora**, gerada no próprio computador (sem internet). Na primeira vez o programa baixa a voz (cerca de 100 MB);
  enquanto isso a Marina fala com a voz do Windows.
- Lista completa: "Marina, o que eu posso falar?" (ou `docs/marina/COMANDOS.md`).

### Celular da Dra.
- **No Wi-Fi da clínica** (não precisa de internet nem de serviço de fora), uma vez em cada celular (Android 10 ou mais novo):
  1. Integrações → Celular da Dra. → **Mostrar o QR code do app**; o celular lê com a câmera e baixa o app **Econcenter**.
  2. Abra o arquivo baixado → se o Android pedir, **Permitir desta fonte** → **Instalar** → **Abrir**.
  3. No PC: escolha quem usa → **Autorizar e mostrar o QR code** → no app, aponte a câmera para o QR. Pronto: a Marina abre.
- O app não precisa de certificado instalado: ele confere sozinho que fala com um computador da clínica.
- Sem o app (só pelo Chrome): a mesma página do QR ensina a instalar o certificado da clínica e usar pelo navegador.
- No celular: abas **Marina**, **Laudo** e **Histórico**, iguais às do PC. Um computador da clínica precisa estar ligado com o
  programa aberto (é ele que grava). "Imprimir no PC" aparece na tela Laudos em **Para imprimir · pedidos do celular**.
- Perdeu o celular? Integrações → Celular da Dra. → **Desativar** (corta em até 1 minuto).

## Auxiliar de laudo
- Mesma tela de Laudos: preenche e marca **Pronto**; a médica revisa e assina.
- "Comparar com laudos anteriores" mostra os exames antigos do paciente lado a lado.

## Administradora
- **Usuários**: criar, perfis e permissões. Senha esquecida: gere uma provisória (a pessoa troca no 1º acesso).
- **Financeiro**: receita do período, por exame, relatório detalhado (PDF), despesas e "Fechar caixa do dia".
- **Configurações**: clínica e logo, aparência (cor e fundo do login), horário, formas de pagamento, assinatura digital.
- **Integrações**: WhatsApp, serviço na nuvem, celular da Dra. (QR code), Google Drive e cópias de segurança ("Fazer cópia agora").

## Se algo der errado
- "Não foi possível conectar ao servidor": confira se o SERVIDOR está ligado. "▸ Mais informações" mostra qual passo falhou e o que fazer.
- "Este cadastro foi alterado em outro computador": a tela recarrega; faça a alteração de novo.
- Suporte: Adalberto Maia da Silva · CNPJ 65.479.772/0001-01 · Caicó/RN.
