<div align="center">

# 🩺 Econcenter

**O sistema da clínica de ultrassom: da agenda ao laudo assinado, com uma assistente que ouve a médica.**

[![Testes](https://github.com/batbeto/MClinic/actions/workflows/testes.yml/badge.svg)](https://github.com/batbeto/MClinic/actions/workflows/testes.yml)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)
![PostgreSQL 16](https://img.shields.io/badge/PostgreSQL-16-336791)
![Windows 10+](https://img.shields.io/badge/Windows-10%2B-0078D4)
![Em português](https://img.shields.io/badge/idioma-portugu%C3%AAs-009C3B)

</div>

---

Feito com e para uma clínica de verdade em Caicó/RN. A recepção marca, a médica dita, a Marina escreve, a médica confere
e assina. Tudo em vários computadores da clínica ao mesmo tempo, com **um banco só**, sem mensalidade de nuvem e sem
apagar nada.

## ✨ O que ele faz

| | |
|---|---|
| 📅 **Agenda** | Dia e semana, vários pacientes no mesmo horário, urgência em vermelho, encaixes, fins de semana e plantões. Paciente novo ganha cadastro na hora. Cancelou? Tem **Desfazer**. |
| 📝 **Laudo estruturado** | Um laudo por exame, criado dos modelos da própria médica. Campos de valor, palavras-chave, conclusões sugeridas, comparação com laudos anteriores e aviso de quanto cabe na folha. Salva sozinho. |
| 🤖 **Marina, assistente de voz** | "Marina, fígado com esteatose leve." Ela encontra a frase da médica e deixa em **amarelo** até a médica confirmar. Aprende os jeitos de falar dela. Nada entra no laudo sem um ✓. |
| 🗣️ **Voz da Dora** | Voz neural em português, gerada **no próprio computador**, sem internet e sem custo por uso. |
| 📱 **Celular da Dra.** | Marina, laudo e histórico num **app Android** leve, pelo **Wi-Fi da clínica**, cifrado de ponta a ponta. Qualquer computador aberto atende; se um fechar, o celular passa para outro. |
| 🖨️ **PDF e assinatura** | Laudo em A4 com a marca da clínica. Assinatura **ICP-Brasil** (VIDaaS, BirdID ou certificado A1/A3), como pede o CFM. |
| 💬 **WhatsApp** | Confirmação com preparo, lembrete na véspera e "resultado pronto". O paciente responde **1** para confirmar ou **2** para remarcar. |
| 💰 **Financeiro** | Receita por período e por exame, caixa do dia por forma de pagamento, despesas e relatório em PDF. |
| 🏥 **Convênios** | Guias SP/SADT que nascem da agenda, lotes, XML TISS e controle de glosas e recursos. |
| 💾 **Cópias de segurança** | Cópia cifrada do banco várias vezes ao dia, com espelho no Google Drive. |

## 🛡️ Feito para dado de saúde

- **Nada é apagado.** "Excluir" desativa, e o banco bloqueia DELETE por regra e por permissão. Toda mudança fica registrada com quem fez e de qual computador.
- **Senhas e segredos sempre cifrados** (PBKDF2, DPAPI, AES-256-GCM). Conta bloqueada após 5 erros.
- **Cada um vê o que pode.** Perfis e permissões: o que a pessoa não pode usar nem aparece na tela.
- **Dois computadores no mesmo cadastro?** O sistema avisa e não deixa um sobrescrever o outro.
- **A IA só sugere.** Tudo o que a Marina propõe espera a confirmação da médica.

## 🏗️ Como fica na clínica

```mermaid
flowchart LR
    S[("SERVIDOR<br/>PostgreSQL + pasta dos laudos")]
    R["Recepção"] --- S
    M["Consultório"] --- S
    A["Auxiliar de laudo"] --- S
    C["📱 Celular da Dra."] -. "Wi-Fi da clínica, cifrado" .-> M
    N["☁️ Nuvem (opcional)<br/>link do paciente e WhatsApp"] -.- S
```

Um computador é o **SERVIDOR** (guarda o banco). Os outros usam o mesmo banco pela rede local e se atualizam em tempo
real. A nuvem é opcional: só serve para o link do laudo do paciente, para as respostas do WhatsApp e para o celular
fora da clínica.

## 🚀 Instalar na clínica

**Precisa de:** Windows 10 (1809) ou mais novo em cada computador, rede local e um computador que fique ligado como SERVIDOR.

1. **No SERVIDOR**, rode `Econcenter-ImplantadorBanco-<versão>.exe`. Em 6 passos o assistente instala o PostgreSQL (se faltar), cria o banco, libera a rede só para a clínica, compartilha a pasta dos laudos e cria o administrador.
2. **Em cada computador**, rode `Econcenter-Cliente-<versão>.exe`. No primeiro uso o assistente acha o servidor sozinho, testa a conexão e guarda tudo cifrado.
3. **Entre como administrador** e preencha *Configurações → Clínica e profissional* (nome, logo, cor). Até lá o sistema mostra "Nome da Clínica".
4. **Celular da Dra. (opcional):** *Integrações → Celular da Dra.* → leia o QR do app com a câmera e instale o **app Econcenter** (Android 10+) → no app, leia o QR de autorização.

O passo a passo de cada função (recepção, médica, auxiliar, administração) está no
[guia rápido da equipe](docs/treinamento/GUIA-RAPIDO.md).

## 👩‍💻 Para quem vai desenvolver

```powershell
dotnet build Econcenter.sln
dotnet test                                                  # 290+ testes de regra e de banco
node docs/marina/testes/especificacao.js                     # testes da Marina (também: cenarios, voz, celular...)
dotnet run --project src/Econcenter.Implantador              # cria o banco local
dotnet run --project src/Econcenter.Desktop                  # abre o app
```

Gerar os instaladores (precisa do [Inno Setup 6](https://jrsoftware.org/isinfo.php)):

```powershell
powershell -ExecutionPolicy Bypass -File tools/gerar-apk.ps1                             # app Android (vai junto no instalador)
powershell -ExecutionPolicy Bypass -File tools/publicar-instaladores.ps1 -Versao 1.0.0   # sai em installer/saida
```

| Pasta | O que tem |
|---|---|
| `src/Econcenter.Core` | Regras puras: laudo, códigos, permissões, voz, correio cifrado do celular |
| `src/Econcenter.Dados` | Banco (Npgsql), integrações, servidor Wi-Fi do celular |
| `src/Econcenter.Desktop` | App WPF + Blazor Hybrid: todas as telas e a Marina |
| `src/Econcenter.Implantador` | Assistente que cria e atualiza o banco no SERVIDOR |
| `src/Econcenter.Nuvem` | Serviço opcional: link do paciente, webhooks e celular fora da clínica |
| `src/Econcenter.Celular` | App Android leve do celular da Dra. (fora da solução; gerar com `tools/gerar-apk.ps1`) |
| `database/migrations` | Estrutura do banco, uma migração por mudança (V001 a V013) |
| `docs/marina` | Motor da Marina, kit de voz, especificação e testes |
| `docs/prototipo` | Protótipo aprovado pela cliente: referência visual de cada tela |
| `installer`, `tools` | Instaladores (Inno Setup) e scripts |

As regras do projeto estão em [`CLAUDE.md`](CLAUDE.md). O andamento está no [roteiro](docs/ROADMAP.md) e no
[status das partes](docs/plano/STATUS.md).

## 🧭 Situação

Pronto no app e testado: agenda, laudo, Marina, voz, celular, financeiro, convênios, WhatsApp, assinatura e cópias.
Falta o teste na clínica com a equipe e com contas reais (WhatsApp, certificado da médica). A IA externa da Marina
espera uma decisão sobre LGPD.

---

<div align="center">

Desenvolvido por **Adalberto Maia da Silva** · Caicó/RN<br/>
Quer usar na sua clínica? Fale com o autor.

</div>
