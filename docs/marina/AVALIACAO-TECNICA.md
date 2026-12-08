# Marina — avaliação técnica (resposta ao §23 da especificação técnica)

> 08/12/2026. Especificação: `docs/marina/ESPECIFICACAO-TECNICA.md` (em inglês, como recebida).
> Feita lendo o app desktop (banco V004, `LaudoRepositorio`, `CampoLaudo`, `MontadorLaudo`, `EditorLaudo.razor`,
> `LinhaLaudo.razor`) e o protótipo (`docs/marina/kit.js`, `motor.js`, telas em `docs/prototipo`).
> **Nada do app foi alterado.** As mudanças estruturais esperam autorização (§23 da especificação).

## Princípio que já vale e continua
Um sistema de laudo, uma regra, um laudo completo, um padrão de impressão. A Marina é opcional e só **propõe**:
quem grava é o serviço do app (`LaudoRepositorio`), e o texto impresso sai do `MontadorLaudo` + `PdfLaudo`.

## 1. O que já existe no app (fonte da verdade)
| Assunto | Onde | Observação |
|---|---|---|
| Laudo, estruturas e linhas | `laudos`, `laudo_estruturas`, `laudo_linhas` (V004) | Linha tem **`id` estável** (sequence) e **`ordem`** (posição na tela) — é exatamente o §12 |
| Campos de valor | `laudo_linhas.campos` (jsonb) + `valores` (jsonb) + `texto_modelo` com `{c1}`… | `CampoLaudo`: Número / Texto / Escolha, unidade, opções, padrão, VN. Campos vazios já são preservados |
| Montagem do texto | `MontadorLaudo` (Core) | Único lugar que transforma linhas + valores em texto |
| Impressão | `PdfLaudo` (QuestPDF) | Um só modelo A4; nada de amarelo, números ou marcas da IA |
| Edição manual | `EditorLaudo.razor`, `LinhaLaudo.razor`, `+ Palavra-chave`, `+ Linha nova`, `+ consideração aqui`, caixas de valor laranja | Validado pela cliente |
| Remover sem apagar | `laudo_linhas.removida`, estruturas com `Removida` | Regra "nada se apaga" |
| Versões | `laudo_versoes` (imutável: pronto, assinado, retificado) | Base para histórico de finalização |
| Pronto / reabrir / assinar | `MarcarProntoAsync`, `ReabrirAsync`, `AssinarAsync` | **Finalização é do desktop** (§6) |
| Trava entre computadores | `AbrirAsync` / `LiberarAsync` (trava "em edição") | |
| Tempo real | `EscutaMudancas` + `TempoReal` (NOTIFY `econ_mudancas`) | Sincronização desktop ↔ celular |
| Segredos | `CofreSegredos` | Chave do Azure, tokens do celular |

## 2. O que dá para reaproveitar do protótipo
- `motor.js` (entende a fala e acha frases do banco da Doutora) e `kit.js` (comandos, sugestões, desfazer, listas,
  ligar/desligar, campos de valor por voz) rodam **sem reescrever** no WebView2 do app (Parte 03 do plano).
- Os 247 testes de `docs/marina/testes/especificacao.js` viram a especificação executável dos serviços .NET.
- O catálogo `docs/marina/COMANDOS.md` (= `MZ.COMANDOS`).

## 3. Adaptações necessárias (o protótipo simplificou)
1. **Identificação por ID estável, não por texto.** O protótipo acha a linha pelo texto (`alvo = l.t`) e a estrutura
   pelo nome. No app, toda sugestão aponta para `laudo_linhas.id` / `laudo_estruturas.id`; o número que a Doutora
   fala é a **posição na tela** (calculada da `ordem`), e a Marina traduz posição → ID no momento do comando (§12).
2. **Gravar pelo serviço do app.** O `MZ.aplicar` do protótipo vira chamadas ao `LaudoRepositorio`
   (incluir linha, trocar texto, trocar valores, remover = `removida = true`, incluir estrutura com o modelo validado).
3. **Valores como dados.** Sugestão de valor muda só `valores[cN]`; nunca vira texto puro (§9). No protótipo isso já
   acontece (a linha mantém `t` com `{cN}`), e as caixas laranja da tela do Laudo/Marina seguem a tela do PC.
4. **Estrutura nova carrega o modelo validado** (§7): no app, usar o modelo da estrutura (frases, campos, ordem);
   no protótipo, "adiciona a estrutura X" ainda cria vazia quando não há modelo — o app deve perguntar como seguir.

## 4. O que falta de verdade (não existe no app nem no protótipo)
| Item da especificação | Situação |
|---|---|
| §11 Reordenar frases e estruturas (mover para cima/baixo, trocar posições) | Falta no protótipo e na voz. No app: só muda `ordem`, sem mexer em `id` |
| §6 Confirmar só texto ou só medidas; "confirmar todas" perguntando se é da estrutura ou do laudo | Falta |
| §8 "Reformular sem mudar o sentido", "corrigir essa frase" (IA generativa) | Depende da decisão do §15 (modelo de IA externo) |
| §15 "Comparar conclusão com os achados", "melhorar a clareza" | Idem — nunca inventar achados |
| §16 Comandos combinados ("rejeite a 1 e confirme a 2") | Parcial: vários comandos iguais na mesma frase já funcionam; mistos faltam |
| §17 Aprendizado de comandos com permissões | Parcial: a Marina aprende frases/apelidos; falta separar por médico/clínica e aprovação |
| §18 Detectar conversa com paciente | Parcial: só responde quando chamada ou no laudo aberto; ignora a própria voz; falta confiança do reconhecimento |
| §2 Celular com o laudo completo e **o mesmo PDF** do desktop | Falta: o celular deve pedir o PDF do `PdfLaudo` (nunca um modelo próprio) |

## 5. Modelo único desktop/celular
O celular **não tem regra própria**: lê o mesmo laudo pelo `Econcenter.Nuvem` (que consulta o mesmo banco) e manda
pedidos; quem aplica é o PC/serviço. A tela "Laudo" do celular é a mesma visão do PC (protótipo: `LAUDO_VIEW`),
só mais compacta.

## 6. Edição compacta no celular
Mostra só o que se edita: estruturas, frases, caixas de valor, botões `+ ✎ ×`, aprovar/rejeitar. Cabeçalho e dados
fixos ficam no modelo, fora da tela principal.

## 7. Impressão no celular
"Imprimir" no celular pede ao servidor o **PDF do `PdfLaudo`** do laudo confirmado. Nada de PDF montado no celular.

## 8. Uso manual com a Marina desligada
Os botões e caixas do laudo são do app e não dependem da Marina. Desligada, ela não interpreta nada.
**Já no protótipo:** "Marina, desativar", "quero trabalhar manualmente", botão ⏻ no canto; "Marina, ativar",
"pode voltar a me ajudar". Os botões continuam funcionando; religar não mexe no que foi feito à mão.

## 9. Ligar/desligar no app
Estado por usuário (configuração), botão discreto no topo, frase de voz; desligada, o reconhecimento só escuta
"Marina, ativar". Ligar/desligar nunca aprova, rejeita, salva nem finaliza nada.

## 10. ID estável × posição
Já existe no banco (`id` × `ordem`). Na fala: "linha 3" = posição; se a Doutora disser "frase identificada como 3"
(raro), a Marina pergunta. Sugestões guardam o `id` e a `versao_linha` (trava otimista).

## 11. Ordenação independente
Mover frase = mudar `ordem` dentro da mesma `laudo_estrutura_id`. Mover estrutura = mudar a `ordem` da estrutura;
as linhas vão junto porque pertencem a ela (nada é copiado). Sugestões de ordem seguem o amarelo.

## 12. Provisório, aprovação, histórico, desfazer e sincronização
Tabelas da V013 (`marina_propostas`, `marina_historico` imutável com o `antes`), estados iguais aos da biblioteca
(`alteracoes-provisorias.js`), desfazer um passo por vez (já testado no protótipo), NOTIFY para o celular.

## Plano incremental (ajuste do `docs/plano`)
- **Parte 02** passa a usar IDs estáveis desde o começo (sugestão → `laudo_linhas.id` + `versao_linha`).
- **Parte 05** inclui as caixas de valor (já como na tela do PC) e os comandos de valor por voz.
- **Nova Parte 05b — Ordenação:** mover/trocar frases e estruturas pelos botões e pela voz, com amarelo.
- **Parte 07** inclui ligar/desligar (botão + voz) e a regra de conversa (§18).
- **Parte 10** inclui a impressão do celular pelo mesmo PDF.
- **Parte 11** (IA externa) cobre reformular/corrigir/comparar conclusão — só depois da decisão do §15.

## O que já entrou no protótipo hoje (08/12)
- Caixas de valor laranja no laudo da Marina (como na tela do PC); valor digitado entra direto e se desfaz.
- Voz: "mostrar os campos vazios", "linha 8, primeiro valor 10,5", "o segundo valor da linha 8 é 4,2" (junta na
  mesma sugestão), "segundo valor 3" sem linha clara → pergunta qual.
- Ligar/desligar a Marina (voz e botão ⏻); desligada não cria nada; os botões continuam.
- "escreve …" põe o texto do jeito falado (na estrutura dita, na selecionada, ou em "Descrição"); sem estrutura clara, pergunta.

## Pedido de autorização
Para seguir no app: (1) aprovação da cliente; (2) autorização para mudar a Parte 02 para IDs estáveis e criar a
Parte 05b (ordenação); (3) decisões já listadas (Azure, §15).
