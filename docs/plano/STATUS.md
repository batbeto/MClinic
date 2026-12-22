# Status do desenvolvimento da Marina

> **22/12/2026:** a Marina saiu do programa do computador (canto, microfone, voz e página de teste). Ela fica só no celular; `ponte.js` e `tela.js` passaram para `docs/marina/app/`. As menções abaixo ao canto do PC são histórico.

> Atualize este arquivo **ao fim de cada parte** (e antes de fechar uma sessão no meio de uma parte).
> É a memória entre as sessões do Claude Code.

- **Aprovação da cliente / liberação da Parte 01:** Adalberto mandou começar a Parte 01 em 08/12/2026 03:32 ("comece parte 01").
- **Branch de desenvolvimento:** `marina/desenvolvimento` (criada na Parte 00)
- **Protótipo de referência:** branch `marina/prototipo-aprovacao`, versão de 08/12/2026 (322 testes)
- **Especificação técnica:** `docs/marina/ESPECIFICACAO-TECNICA.md` · avaliação: `docs/marina/AVALIACAO-TECNICA.md`
- **Autorização para mudanças estruturais** (IDs estáveis na Parte 02, ordenação na 05b): **dada pelo Adalberto em 08/12/2026** ("gostei de tudo… comece o desenvolvimento").
- **Decisões pendentes:** conta do Azure para a voz da Francisca (Parte 08); §15 modelo de IA + OmniRoute (Parte 11);
  candidatos da biblioteca (`biblioteca/CANDIDATOS.md`, itens 1–15)

| Parte | Situação | Data | Commit | Observação |
|---|---|---|---|---|
| 00 Preparação | **pronta** | 08/12/2026 | ver `git log` (Marina P00) | build ok, 191 testes do app, protótipo 322/35/5/8 |
| 01 Banco V013 | **pronta** | 08/12/2026 | ver `git log` (Marina P01) | V013 em database/migrations; versão 13 |
| 02 Repositório | **pronta** | 08/12/2026 | ver `git log` (Marina P02) | MarinaRepositorio + AplicadorMarina; 28 testes novos/da Marina |
| 03 Ponte WebView2 | **pronta** | 08/12/2026 | ver `git log` (Marina P03) | ponte JS↔C#; 13 testes C# novos (232 no total), ponte.js 18, fumaça 12 |
| 04 Laudo: sugestões | **pronta** | 08/12/2026 | ver `git log` (Marina P04) | cartões amarelos na tela Laudos; 7 testes novos |
| 05 Laudo: botões e pesquisa | **pronta** | 08/12/2026 | ver `git log` (Marina P05) | + ✎ × diretos, caixa com a pesquisa, desfazer; 8 testes novos |
| 05b Ordenação | **pronta** | 08/12/2026 | ver `git log` (Marina P05b) | ↑ ↓ em linhas e estruturas; 7 testes novos |
| 06 Revisão, confirmar, imprimir | **pronta** | 08/12/2026 | ver `git log` (Marina P06) | revisada, confirmar só sem amarelo, cartão Imprimir; 19 testes novos |
| 07 Marina no canto + voz | **pronta** | 08/12/2026 | ver `git log` (Marina P07) | canto do protótipo na tela Laudos, ganchos, ⏻ por usuário; base de conhecimento no Implantador; 8 testes C# novos, tela.js 26 |
| 08 Voz da Marina (Dora) | **pronta** | 12/12/2026 | ver `git log` (Marina P08) | Dora (Kokoro, grátis, no próprio aparelho) no PC e no celular; frases do laudo só quando pedir; voz.js 18, 2 testes C# |
| 09 Tempo real | **pronta** | 09/12/2026 | ver `git log` (Marina P09) | NOTIFY de sugestões, histórico e impressão recarrega a tela; aviso padrão de conflito; 2 testes novos |
| 10 Celular | **pronta** | 11/12/2026 | ver `git log` (Marina P10) | página /c na nuvem, cifra de ponta a ponta, QR code em Integrações, fila de impressão do PC; sem migração; 5 testes C# novos, celular.js 13 |
| 11 IA externa (§15) | aguardando decisão da cliente | | | sem decisão sobre provedores e LGPD não começa (regra da parte) |
| 12 Entrega | **pronta** (falta o teste na clínica) | 12/12/2026 | ver `git log` (Marina P12) | CI pronto para ativar (tools/ci); guia rápido com a Marina, o celular e a Dora; roteiro e nuvem atualizados |

## Notas para a próxima parte
**App Android do celular (12/12/2026)** — pedido do Adalberto: um app leve em vez da página "na tela inicial".
- `src/Econcenter.Celular` (.NET para Android, sem pacotes; **fora do Econcenter.sln**): uma tela com a MESMA página `/c` dos PCs.
  Gerar: `tools\gerar-apk.ps1` (instala o workload android, o Android SDK e o Java na 1ª vez) → `installer\redist\Econcenter-Celular.apk`;
  o instalador do cliente leva o APK e cada PC oferece em `http://IP:8480/` (QR "1º passo" em Integrações → Celular da Dra.).
- Sem instalar certificado: o QR de autorizar agora leva `?ca=` (SHA-256 da autoridade da clínica, `Core/Celular/Pareamento.cs`, o
  mesmo arquivo no PC e no app); o app baixa a autoridade do PC, confere a impressão e só aceita certificados assinados por ela.
- O WebView não tem a voz do Chrome: `Nuvem/Celular/android.js` (vai no celular.html) entrega à página o SpeechRecognizer e o
  TextToSpeech do Android com a mesma cara de `SpeechRecognition`/`speechSynthesis` (o kit não mudou). App ↔ página por
  `prompt("econ-app:…")`, só das origens conferidas. PDF do laudo abre no leitor do Android (fica só no cache do app, 1 dia).
- Testes: `node docs/marina/testes/android.js` (18) e `PareamentoTestes`. **Falta**: Android de verdade (bip do microfone, voz, QR).

**Celular no Wi-Fi da clínica (12/12/2026)** — pedido do Adalberto: o celular da Dra. funcionando **sem o serviço na nuvem**.
- Cada PC com o programa aberto serve a MESMA página do celular em `https://IP:8443/c` e atende ali mesmo (`ServidorWifi`, Kestrel
  dentro do programa; o mesmo `Correio`, agora em `Core/Celular`, e a mesma `PonteCelularLaco`, sem trava). Se o PC fechar, o
  celular muda sozinho para outro PC aberto (lista em `econ.configuracoes`, chaves `celular.wifi.pc.*`, renovada a cada minuto).
- HTTPS sem nuvem: autoridade de certificado da clínica criada uma vez (`celular.wifi.ca`, chave cifrada pelo CofreSegredos);
  cada PC emite o seu certificado (nome, nome.local, IPs). O celular instala a autoridade **uma vez** pela página
  `http://IP:8480/` (QR code em Integrações → Celular da Dra. → "1º passo").
- Firewall: o instalador novo libera as portas 8443/8480 só na rede privada; nos PCs já instalados, rodar uma vez
  `tools\liberar-celular-wifi.bat` como administrador (e a rede Wi-Fi do Windows precisa estar como **Privada**).
- A voz da Dora no celular vem do próprio PC (a que ele já baixou). Com o serviço na nuvem configurado, os dois modos convivem.
- Celular: um 401 logo depois de autorizar ou de abrir o PC não derruba mais o acesso (espera ~2 min); autorizar/desativar no PC
  vale na hora (a ponte ouve `celulares`).
- Testado aqui: `CelularWifiTestes` (certificado e pedido cifrado ponta a ponta) e o Chrome do "celular" falando com o PC
  (página do certificado, abrir paciente, sugerir, lista de PCs, voz da Dora vinda do PC). **Falta**: Android de verdade.

**Parte 12 (12/12/2026)**
- CI: `tools/ci/testes.yml` (GitHub Actions, Windows) — **para ativar, copie para `.github/workflows/testes.yml`** (o Claude não
  pode gravar na pasta `.github`). Faz: build, `dotnet test` (os testes de banco são pulados lá: sem
  PostgreSQL nem config.ini) e os 8 testes da Marina em Node. Os testes de banco continuam rodando no PC pelo `.bat` de cada parte.
- `docs/treinamento/GUIA-RAPIDO.md`: Marina (comandos mais usados, amarelo/confirmar, "lê…"), a Dora e o celular da Dra.
- `docs/ROADMAP.md` e `docs/nuvem/LEIA-ME.md` atualizados (endereços /c, publicar de novo depois de mudar a página do celular).
- Instalador: nada novo precisa ir junto (a voz o app baixa sozinho; QRCoder vai no publish do Desktop).
- **Falta (com a Doutora)**: teste na clínica — voz da Dora no PC dela, celular de verdade com a nuvem publicada, impressão
  pedida pelo celular. Anotar os ajustes como novas partes aqui.
- **Próxima**: Parte 11 quando a cliente decidir o modelo de IA e os provedores (LGPD). Depois: revisão de segurança.

**Parte 08 (12/12/2026)** — **a Dora** no lugar da Francisca/Azure (o Adalberto ouviu e aprovou: "adorei a Dora, coloca em tudo").
- Grátis e sem terceiros: Kokoro-82M int8 (Apache 2.0) + onnxruntime-web 1.31.1 (MIT), rodando no aparelho. Nada do que a
  Marina fala sai do aparelho. O pacote grande (modelo 92 MB + motor 15 MB) é baixado uma vez de endereços fixos
  (GitHub do kokoro-onnx e jsDelivr/unpkg) e só é aceito com o SHA-256 certo (`Core/Voz/PacoteDora`).
- PC: `VozDora.Iniciar()` depois do login (Rotas); JS em `index.html` (`econMarina.iniciarVoz`) pede os arquivos grandes ao C#
  (`[JSInvokable("VozArquivo")]`) e os pequenos ao `wwwroot/js/marina/voz/`. Sem pacote ainda: voz do Windows, tenta a cada minuto.
- Celular: `/c/voz/{arquivo}?c={hash do token}`; o serviço responde 503 enquanto baixa (o celular usa a voz do aparelho).
  Os arquivos ficam no Cache Storage do celular (`econ-voz-1`).
- Fonemas: palavras dos laudos/Marina pelo léxico (4.392 palavras, gerado com o espeak-ng: rodar
  `python docs/marina/gerar_lexico_voz.py` quando entrar vocabulário novo — precisa de `pip install kokoro-onnx`); nomes pelas
  regras de `voz.js` (68% idênticas ao espeak-ng; o resto, perto).
- **Frases do laudo só quando a Doutora pede**: `semFrases()` tira da fala o que está entre “ ”; `pediuLeitura()` reconhece
  "lê…", "repete", "como ficou?", "o que você mudou?". O texto na tela não muda.
- No celular a Marina agora diz "Ficou em amarelo." (antes "Aprove no PC.") — o celular confirma nos cartões.
- Velocidade medida aqui (CPU fraca de 2 núcleos, 1 thread): ~1,1 s por segundo de fala; "Pronto!" ~1,3 s (as falas comuns ficam
  prontas antes). No PC da clínica deve ser mais rápido. **Não testado aqui**: o WebView2 de verdade (DotNetStreamReference) e um
  celular de verdade (Android/iPhone) — testado no Chrome (página do celular e uma página de teste).

**Parte 10 (11/12/2026)** — celular da Dra. com **nuvem cifrada** (escolha do Adalberto).
- Como funciona: Integrações → **Celular da Dra.** autoriza (quem usa + nome) e mostra um QR code `{nuvem}/c#{token}.{chave}`.
  O que vem depois do `#` nunca vai a servidor: fica no celular. O banco guarda só o hash do token (`celulares`, V013);
  a chave de cada celular = HMAC-SHA256(chave da clínica, hash do token), e a chave da clínica fica nos segredos cifrados da
  integração "nuvem" (`chave_celulares`, criada no 1º celular). **Sem migração nova** (banco continua na versão 13).
  Desativar corta o acesso em até 1 minuto.
- O serviço na nuvem só **repassa envelopes AES-256-GCM** (`Correio`, em memória, 10 min): `/c` (página), `/c/api/pedido`,
  `/c/api/respostas` (celular, header `X-Econ-Celular`); `/api/celular/canais|pedidos|respostas` (clínica, `X-Econ-Chave`).
- No PC: `PonteCelular` (Desktop) → `PonteCelularLaco` (Dados) liga depois do login; **um computador só atende** (advisory
  lock no banco). Cada celular vira uma "estação" `Celular CEL-…` com o usuário dele; o `AgenteCelular` usa os MESMOS
  repositórios do PC (PonteMarina, MarinaRepositorio, LaudoRepositorio, ImpressaoRepositorio, PdfLaudo). Mudança no banco
  (NOTIFY) vira aviso "mudou" para os celulares na hora (teste local: 0,5 s).
- A página do celular é gerada do protótipo: `python docs/marina/build_celular_app.py` (Celular.tpl.html + kit + motor + ponte +
  tela + mini-dc + `src/Econcenter.Nuvem/Celular/celular.js`) → `celular.html` embutido no serviço. **Rodar de novo sempre que
  mudar kit.js, motor.js, ponte.js, tela.js ou a tela do celular** (o `testes/celular.js` confere).
- Kit: ganchos novos `saidaCelular` (PDF / imprimir no celular = o PDF do PdfLaudo pedido ao PC), `filaPC` ("Imprimir no PC" →
  `laudo_impressoes` na_fila) e `reordenar` ("‹ ›" no celular grava a ordem da fila no banco). Sem os ganchos, o protótipo segue igual.
- Tela Laudos: cartão **"Para imprimir · pedidos do celular"** (Abrir para imprimir → imprime o MESMO pedido; Tirar da fila).
- Testado aqui de ponta a ponta (nuvem local em HTTPS + agente + PostgreSQL 16 + Chrome do celular): abrir paciente, sugerir por
  texto, confirmar no cartão, confirmar o laudo, imprimir no PC (e "já está na fila"), aviso em tempo real, celular sem QR.
  **Não testado aqui**: o PDF (o QuestPDF não roda neste ambiente; o teste C# `Fila_do_PC_e_PDF_so_de_laudo_confirmado` roda no PC),
  a tela de Integrações/QR e o cartão da fila (só no build do Windows) e um celular de verdade (microfone pede HTTPS: ok na nuvem).
- Pacote novo: **QRCoder 1.6.0** (MIT) só no Desktop, para o QR code.
- Para usar: publicar o `Econcenter.Nuvem` de novo (a página vai dentro), Integrações → Celular da Dra. → ler o QR code.
- Pendente para a 08 (voz): no celular a Marina ainda diz "Aprove no PC." depois de sugerir; agora o celular confirma nos cartões.

**Parte 09 (09/12/2026)** — a 08 continua esperando a conta do Azure.
- A tela Laudos agora ouve também `marina_historico` e `laudo_impressoes` (além de atendimentos, exames, laudos e
  `marina_propostas`): o que o celular ou outro computador faz nas sugestões, nas decisões e na impressão aparece sozinho
  (o recarregar já existia em `PaginaBase.AoMudarNoBanco`, 400 ms de espera; a própria estação é ignorada pela `EscutaMudancas`).
  Recarregar não mexe no texto que a Doutora está digitando: `CarregarAsync` só relê o laudo quando ele está travado por outro.
- Conflito com um aviso só: **"Esta sugestão foi alterada em outro computador."** (`PonteMarina.ConflitoSugestao`, falado pela
  Marina; na tela, com "Recarreguei: confira e decida de novo."). O kit usa a mesma frase (aviso ao celular e decisão por voz).
- Trava "em edição" do laudo sem mudança (continua valendo).
- Testes: `MarinaTempoRealTestes` (LISTEN/NOTIFY de verdade entre duas estações; decidir o que mudou em outro computador não grava).
- **Não testado em dois computadores de verdade**: abrir o mesmo atendimento na sala e na recepção e conferir.
- **Próxima: Parte 10 (celular)**, ou a 08 se a conta do Azure chegar.

**Parte 07 (08/12/2026)**
- **Falas curtas** (pedido do Adalberto, 08/12, depois da P07): a Marina ficou simpática e objetiva — uma frase, cita só o
  começo da frase do laudo, “Doutora” no máximo uma vez, sem instruções na resposta (ficam em “Comandos da Marina”). Regra em
  `docs/marina/ESPECIFICACAO.md` §8.1 e 3 conferências novas em `testes/especificacao.js` (325). Leituras pedidas continuam inteiras.
  O histórico do banco continua com o texto completo (`MarinaRepositorio.DesfazerAsync` fala curto e registra inteiro).
- Canto da Marina na tela Laudos = o **mesmo do protótipo**: `docs/marina/build_app.py` lê o `WIDGET`/`MZ_CSS` do `build2.py` (sem
  regravar as telas do protótipo) e gera `wwwroot/js/marina/canto.js` + a cópia de `mini-dc.js`. Mudou o canto no protótipo → rode
  `python docs/marina/build_app.py`. O "📋 Laudo" do canto fica escondido (o laudo já está na tela), como na página de teste.
- `wwwroot/js/marina/tela.js` (`EconMarinaTela.criar/montar`): monta o `MarinaAssistente` (canto, `cantoPadrao`) com os ganchos:
  contexto e fila vindos da tela (`Dados/Marina/TelaKit.cs`: `Contexto`, `Pacientes`, `Chave`), decidir/desfazer pela ponte, e
  `Focar`/`Comecar`/`Finalizar`/`Imprimir`/`Mudou` no C# (`[JSInvokable]` em `Laudos.razor`, os mesmos caminhos dos botões, com
  "voz" no histórico). Abrir outro paciente/exame: o que a Doutora disser enquanto o laudo abre **espera o laudo novo** (até 8 s; depois
  a Marina pede para repetir) — nunca cai no laudo anterior. Confirmar pela Marina fica no mesmo exame (para "imprimir" em seguida).
- Dados da Marina no app vêm do banco: `Dados/Conhecimento/ConhecimentoKit.DadosAsync` (MOD/LIB/CONC do kit a partir do catálogo).
- ⏻ / "Marina, desativar" / "quero trabalhar manualmente" / "Marina, ativar": o kit já fazia; a ponte guarda `econ.marina.desligada`
  **por usuário** (`ponte.usuario(id)`), e o "mãos livres" também é lembrado por usuário. Desligada: não interpreta, não sugere; os botões continuam.
- **Base de conhecimento no Implantador** (pedido do Adalberto): `Dados/Conhecimento/BaseConhecimento.cs` exporta/importa
  `database/conhecimento/base-conhecimento.json` (exames: nome, TUSS, duração, preparo, conclusão normal; estruturas; palavras-chave;
  vínculos; modelos com as linhas; conclusões). **Nada de paciente, financeiro, preço, convênio, médico, usuário ou configuração.**
  Vai embutido na DLL do Dados; o Implantador carrega na instalação nova e acrescenta o que for novo na atualização (nunca apaga,
  nunca muda o que já existe; modelo que já existe fica como está). Linha de comando: `--conhecimento arq.json`, `--sem-conhecimento sim`,
  `--exportar-conhecimento arq.json` (gera o pacote a partir do `--banco`, ex.: o de desenvolvimento com os ajustes da Dra.).
  Hoje a V005 já traz os mesmos dados: numa instalação nova o passo confere e diz "nada novo"; o pacote serve para levar o que for
  ajustado depois (exportar do banco de desenvolvimento → trocar o json → novo Implantador).
- **Não testado com voz de verdade no app** (precisa do Windows com microfone e login): abrir Laudos e testar as frases do `COMANDOS.md`
  lado a lado com a página de teste.
- **Próxima: Parte 08 (voz Francisca/Azure)** — aguardando a conta do Azure; se não vier, seguir para a 09 (tempo real).

**Parte 06 (08/12/2026)**
- Revisada: `MarinaRepositorio.RevisarAsync` guarda no "antes" do histórico a assinatura da estrutura (`TelaMarina.Assinatura`:
  linhas, valores, imprimir e ordem). `ConferirRevisadasAsync(l)` tira a marca de quem mudou ("Revisão desmarcada: a estrutura mudou");
  a tela chama depois de cada gravação automática e avisa. Decidir sugestão já desmarcava (Parte 02). Sem migração nova.
- Confirmar exame = o botão "Laudo de X pronto" (rótulo aprovado mantido): agora `MarinaRepositorio.FinalizarAsync` (bloqueia com
  amarelo; histórico "finalizar"); o botão fica desligado com o aviso "Decida as N sugestões…". Reabrir → `MarinaRepositorio.ReabrirAsync`
  ("reabrir"). Pela voz, a Marina pergunta e a Doutora diz "sim" (kit, gancho `finalizarExame` — ligar na Parte 07).
- Impressão: `Dados/Impressao/ImpressaoRepositorio.cs` — `EstadoImpressao` (preparado → solicitado → enviado → concluído; falhou; na_fila/
  retirado do celular), `PodeIr`, `Texto` ("enviado" diz "confira se saiu"; "Impresso" só em concluído) e `NomeParaMostrar` (nunca IP).
  `PrepararAsync` (o banco recusa laudo não confirmado), `MudarAsync` (ordem certa + trava otimista; "enviado" grava "imprimir" no
  histórico) e `DoLaudoAsync`. Desktop: `Servicos/Impressoras.cs` (impressoras do Windows, locais e da rede; manda as páginas A4 em
  300 dpi — as mesmas imagens da prévia — pelo XPS do WPF). Cartão Imprimir na lateral só com o laudo confirmado: escolher impressora,
  Imprimir, últimas 3 com o estado e "Saiu certinho" / "Não saiu".
- Folha sem nada da Marina: teste confere que sugestão pendente e números não entram no texto da folha (o PDF usa o mesmo `Montar()`).
- **Ainda não testado com impressora de verdade** (precisa do app aberto com login): conferir na clínica.
- **Próxima: Parte 07 (Marina no canto e voz)** — ligar o `MarinaAssistente` à tela Laudos com os ganchos da ponte (decidir, desfazer,
  finalizarExame → `FinalizarAsync` com a pergunta "sim", imprimir → cartão Imprimir).

**Parte 05b (08/12/2026)**
- Reaproveitado: a mudança de lugar já existia no `AplicadorMarina` (Parte 02, `Ordenacao` da biblioteca 1.1.0: mover, trocar,
  destino relativo) e os comandos de voz já estavam no kit e no `docs/marina/COMANDOS.md` ("sobe/desce a linha 5", "coloca a linha 7
  depois da 3", "troca as linhas 4 e 5", "sobe a estrutura 3", "troca as estruturas 2 e 3") — o kit não mudou.
- `AcoesDaDoutora`: `AndarLinha` (uma casa dentro da estrutura, a partir de onde está; na ponta devolve null), `AndarEstrutura` (as
  linhas e as sugestões delas vão junto: as sugestões apontam o id da linha), `TrocarLinhas` (só na mesma estrutura; outra estrutura →
  "confirme antes") e `BotaoSubstitui` (sugestão amarela de lugar do mesmo item sai quando a Doutora usa ↑ ↓, como o `moverBotao`).
  Destino sempre relativo (depois de outra / no começo), nunca número. Só a ordem muda: id, texto, valores e histórico ficam.
- Tela: ↑ ↓ nas linhas (`LinhaLaudo`: `PodeSubir/PodeDescer`, somem na ponta) e no cabeçalho de cada estrutura (`EditorLaudo`).
  Entram direto (histórico "Mudou de lugar (botão)", aviso com Desfazer) e o que mudou de lugar fica verde.
- O `LaudoRepositorio.GravarAsync` continua gravando a ordem de todas as linhas a cada gravação (já era assim); trocar por
  `Ordenacao.OrdensQueMudaram` fica como melhoria, se um dia pesar.
- (feita na Parte 06) revisão, confirmar exame e imprimir.

**Parte 05 (08/12/2026)**
- `Dados/Marina/AcoesDaDoutora.cs`: cada botão vira uma `PropostaMarina` (forma "clique", falou "(botão)") — `IncluirDepois`,
  `IncluirNoFim`, `Editar`, `Tirar`, `IncluirEstrutura` (depois de outra ou no começo), `Conclusao` (acrescentar/editar; a normal é
  trocada), `DaFrase` (frase do banco com os campos; escolhas no padrão, o resto vazio "—") e `Digitado`. Linha ainda não salva → "espere
  o laudo salvar". A tela grava com `MarinaRepositorio.AplicarDiretoAsync` (sem amarelo, histórico "clique", foto de antes).
- `PassoDetalhado` ganhou `DoBotao`/`Mostrar` (o "propor" do botão não aparece no histórico; "Incluiu/Editou/Tirou (botão)").
- Desktop: `Componentes/Laudos/CaixaEdicao.razor` — **a única pesquisa**: a busca de palavras-chave que já existia ("+ Palavra-chave",
  frases da estrutura, todas com a busca vazia, "sugere na conclusão") e a de conclusões (2 letras) foram movidas para ela; serve
  para "+" na linha (depois dela), "+" da estrutura (no fim), "✎" (troca, texto vem preenchido), "+ Estrutura" (catálogo ou nome
  livre), "+" do topo (estrutura no começo), "+"/"✎" da conclusão e "Sugestões das frases usadas". Enter usa o texto, Esc fecha.
  `EdicaoDoutora.cs` (`ModoEdicao`, `EscolhaEdicao`). Saíram da tela: "+ Palavra-chave", a busca solta de conclusões e o cartão
  "Incluir outra estrutura só neste laudo" (viraram "+", a caixa e "+ Estrutura"). "+ Linha nova" fica só para estrutura ainda sem id.
- `LinhaLaudo`: `Botoes` mostra "+ ✎ ×" nas linhas salvas (não em considerações); sem eles ficam "Editar"/"Remover" de antes.
- `Laudos.razor`: `Direto` (salva o digitado, aplica, relê, verdes, aviso com **Desfazer**) e "↶ Desfazer" na faixa (um passo por vez,
  `MarinaRepositorio.DesfazerAsync`). O histórico e o desfazer valem para todos que preenchem o laudo; o amarelo, só com `marina_usar`.
- Valores (caixas laranja "—"): continuam como estavam (só `valores[cN]` muda). A voz "linha 8, primeiro valor 10,5" e "mostrar os
  campos vazios" já estão no kit; entram no app com a Marina falando (Parte 07).
- (feita na Parte 05b) ordenação ↑ ↓.

**Parte 04 (08/12/2026)**
- `Dados/Marina/TelaMarina.cs`: monta o que a tela mostra (sem banco, testado): `TelaSugestoes` com números das estruturas/linhas
  (iguais ao `PosicoesLaudo`, só na tela), `CartaoSugestao` (número da linha que muda ou o próximo livre, descrição, texto, origem
  "no PC · por voz", lugar Linha/Estrutura/Conclusão/Geral, pode editar, pode ensinar), linhas riscadas, estruturas que saem;
  `LinhasQueMudaram(antes, depois)` = as verdes.
- Repositório: `HistoricoDetalhadoAsync` (quem, quando, PC/celular, voz/botão, antes/depois; mais novo primeiro) e `PassoDetalhado`.
  Sugestão com `LinhaId` e sem `AlvoTexto` agora guarda o texto de antes (para o histórico).
- Desktop: `Componentes/Laudos/CartaoMarina.razor` (cartão amarelo: ✓ Confirmar, Editar, ✕ Rejeitar, ✓ Confirmar e ensinar),
  `FaixaMarina.razor` ("N sugestões esperando", "Confirmar todas as sugestões", estruturas novas, histórico), `PedidoSugestao.cs`.
  `EditorLaudo`/`LinhaLaudo`: números discretos, cartão embaixo da linha/estrutura/conclusão, riscada, verde. CSS em `laudo.css` (`.mz-*`).
- `Laudos.razor`: com `marina_usar` carrega pendentes + histórico ao abrir o exame, liga a Marina do WebView (`MarinaPonte.VincularAsync`,
  chave "código do atendimento|exame") e escuta `marina_propostas` no tempo real. Decidir: salva o que estava digitado, chama
  `MarinaRepositorio` com a versão vista (trava otimista), relê o laudo e marca verdes por ~12 s. Conflito → aviso e lista recarregada.
  "Confirmar e ensinar" grava a palavra-chave no catálogo (só com `ex_cadastro`).
- **Falta (próximas partes):** "Laudo pronto" ainda não bloqueia com sugestão em amarelo (Parte 06, `FinalizarAsync`); botões + ✎ ×
  e pesquisa pela Marina (Parte 05); a Marina falando na tela (Parte 07).
- (feita na Parte 05) botões e pesquisa.

**Parte 03 (08/12/2026)**
- Kit: `MZ.armazem` é o ponto único de troca (`MZ.ler`/`MZ.gravar` passam por ele; `MZ.usarArmazem(a)` troca). No protótipo continua o
  localStorage (322/35/5/8 iguais). Gancho novo no `MarinaAssistente`: `opts.desfazer(key, quem)` → Promise com a frase; com ele,
  quem desfaz é o banco. (Os ganchos `decidir`, `finalizarExame` e `imprimir` já existiam.)
- `wwwroot/js/marina/`: `motor.js` e `kit.js` são **cópias** de `docs/marina` com 1 linha de aviso no topo (o teste `ponte.js` confere
  que são iguais — mudou o kit, copie de novo); `ponte.js` (armazém em memória → pedidos ao C#); `teste-fumaca.js`.
- `ponte.js`: as chaves `econ.marina.propostas|historico|revisadas` ficam em memória; cada mudança vira pedido, na ordem: sugestão nova →
  `propor`; `nova` mudou → `editar`; saiu sem decidir → `retirar`; "confirmar"/"rejeitar" no histórico → `decidir` (seguidas viram uma, tudo
  ou nada); botão (`falou: "(botão)"`) confirmado junto → `aplicar`; revisada → `revisar`; "conflito" → `registrar`. Erro ou desfazer →
  volta o estado do banco (ids do kit preservados; os que vieram do banco são `b<id>`). Outras chaves ficam no localStorage do WebView2.
  **Finalizar, reabrir, imprimir e fila de impressão não passam pela ponte**: são da tela (ganchos `finalizarExame`/`imprimir`, Parte 06).
- C#: `Dados/Marina/TradutorKit.cs` (kit pelo nome/texto ↔ ids; `LaudoParaKit` = o "L" que o kit usa) e `PonteMarina.cs` (lote JSON →
  `MarinaRepositorio`; resposta `{ids, erro, disse, estado}`). Repositório ganhou `RetirarAsync` e `RevisadasAsync`; o `incluir` do
  `AplicadorMarina` agora respeita `Destino` (antes/início) para o `antesT`/`inicio` do protótipo.
- Desktop: `Servicos/MarinaPonte.cs` (singleton; `[JSInvokable] Carregar/Executar`; exige `marina_usar`), `GarantirAsync(js)` e
  `VincularAsync(js, "código|exame", laudoId)` — **a tela Laudos (Parte 04) chama `VincularAsync` ao abrir o exame** e recarrega o laudo no
  `econMarina.ponte.aoMudar`. Microfone: `MainWindow` libera só `Microphone` para a origem do app (0.0.0.1/0.0.0.0), recusa as outras.
- Página **Marina (teste)** (`/marina-teste`, só no build Debug e para admin com `marina_usar`): cria um laudo de teste no banco de
  desenvolvimento e roda 12 conferências (amarelo, confirmar → histórico, rejeitar, revisada, botão, desfazer ×2, conflito).
- Testes: `MarinaTradutorKitTestes` (8, sem banco), `MarinaPonteTestes` (5, banco); `node docs/marina/testes/ponte.js` (18, C# simulado).
  Antes de enviar, rodei aqui kit + ponte.js + C# + PostgreSQL 16 de verdade: ponta a ponta 10/10 e o teste de fumaça 12/12.
- (feito na Parte 04) usar `MarinaPonte.VincularAsync` na tela Laudos e mostrar os cartões amarelos a partir de
  `MarinaRepositorio.PendentesAsync` (ou do `econ.marina.propostas` do kit, que já vem do banco).

**Parte 02 (08/12/2026)**
- `src/Econcenter.Dados/Marina/`:
  - `PropostaMarina.cs`: `PropostaMarina` (ids estáveis: `EstruturaId`, `LinhaId`, `RefLinhaId`, `RefEstruturaId`, `Destino`, `Ordem`),
    `LinhaNova` (texto + campos + valores, JSON igual ao protótipo), `TipoProposta`, `SituacaoProposta`, `QuemPediu`, `PassoMarina`.
  - `AplicadorMarina.cs`: aplica cada tipo no `LaudoEdicao` em memória (sem banco); `PosicoesLaudo` traduz o número da tela → id.
    Mudar de lugar usa `Ordenacao` da biblioteca.
  - `MarinaRepositorio.cs`: `ProporAsync`, `PendentesAsync`, `LerAsync`, `EditarAsync`, `DecidirAsync` (id → versão vista; tudo ou
    nada; `ConflitoEdicaoException`), `AplicarDiretoAsync` (botões da Doutora), `DesfazerAsync` (um passo por vez),
    `RevisarAsync`/`RevisadaAsync`, `HistoricoAsync`, `RegistrarAsync` (finalizar/reabrir/imprimir/fila), `FinalizarAsync`
    (só sem amarelo), `ReabrirAsync`, `Resumo`.
- Decisão = mesma transação: lê o laudo (`LaudoRepositorio.LerAsync`, agora `internal`), aplica, grava
  (`LaudoRepositorio.GravarAsync`, agora `internal`, trava otimista do laudo), guarda no histórico a **foto de antes**
  (linhas e estruturas pelo id, inclusive tiradas) e tira a marca de revisada da estrutura que mudou.
- Desfazer: volta a foto (nada se apaga, então volta exato). Confirmar/rejeitar da Marina → cópia pendente (o banco não deixa
  a decidida voltar); botão da Doutora → só o laudo. "propor" ainda pendente → sugestão `desfeita`.
- `lib/Biblioteca.Base` = cópia da biblioteca 1.1.0 (o repositório compila sozinho). Atualizar: ver `lib/Biblioteca.Base/VERSAO.txt`.
- Testes: `MarinaAplicadorTestes` (11, sem banco), `MarinaRepositorioTestes` (11, banco), `LaudoDeTeste` (ajudante comum, usado
  também por `MarinaBancoTestes`). Rodados antes num PostgreSQL 16 com V001–V013: 28 de 28.
- (feito na Parte 03) o JS da Marina (kit) chama o `MarinaRepositorio` pelo app; o JS só pede, quem decide é o C#.

