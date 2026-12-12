# Serviço na nuvem (Econcenter.Nuvem)

Único pedaço do sistema fora da clínica. **Não acessa o banco da clínica**: o programa da clínica publica o
resultado do paciente e busca aqui as respostas do WhatsApp.

| Endereço | Para quê |
|---|---|
| `GET /r/{token}` | Página do paciente: pede o código de acesso de 6 números e mostra os laudos para baixar |
| `POST /webhooks/whatsapp/{uazapi\|zapi\|meta}` | Avisos do provedor (mensagens recebidas e status entregue/lida) |
| `GET /webhooks/whatsapp/meta` | Verificação do webhook da Meta (`hub.challenge`) |
| `/api/...` | Só para o programa da clínica (cabeçalho `X-Econ-Chave`) |
| `GET /c` | Celular da Dra. (Marina): página gerada do protótipo; só funciona com o QR code de Integrações |
| `/c/api/...`, `/api/celular/...` | Correio do celular: só envelopes cifrados de ponta a ponta (a nuvem não lê) |
| `GET /c/voz/{arquivo}` | Voz da Dora para o celular (modelo e motor baixados uma vez, SHA-256 conferido) |
| `GET /saude` | Monitoramento |

## Configuração (variáveis de ambiente)

```
Nuvem__ChaveApi=<a mesma "Chave da API" de Integrações › Serviço na nuvem; mínimo 24 caracteres>
Nuvem__ChaveWebhook=<a mesma "Chave dos webhooks" (UAZAPI e Z-API)>
Nuvem__MetaVerifyToken=<o "Token de verificação do webhook" de Integrações › WhatsApp (só API oficial)>
Nuvem__MetaAppSecret=<o "App Secret" do app da Meta (só API oficial)>
Nuvem__Pasta=/dados/econcenter      # onde ficam eventos e PDFs publicados (disco persistente)
```

Nunca coloque as chaves no `appsettings.json` versionado. Em "Integrações › Serviço na nuvem", o botão **Gerar**
cria as duas chaves: copie para o servidor antes de salvar.

## Publicar

Qualquer hospedagem com .NET 10 e HTTPS (Azure App Service, um VPS com Caddy/Nginx, etc.):

```
dotnet publish src/Econcenter.Nuvem -c Release -o saida/nuvem
```

- Precisa de **HTTPS** (o cookie de acesso ao resultado é `Secure`).
- A pasta `Nuvem__Pasta` precisa ser persistente (não pode sumir ao reiniciar).
- Uma limpeza diária tira da nuvem eventos com mais de 30 dias e resultados vencidos há mais de 7 dias.
- A página do celular vai **dentro** do serviço: depois de mudar o kit/a tela do celular, rode
  `python docs/marina/build_celular_app.py` e publique de novo.
- Na primeira vez que um celular pede a voz, o serviço baixa ~107 MB (modelo da Dora e motor) para `Nuvem__Pasta/voz`.

## Segurança

- O link leva um token aleatório de 32 bytes; a nuvem guarda só o **hash** do token e do código.
- 5 códigos errados bloqueiam o link por 15 minutos.
- Webhooks: Meta conferida pela assinatura `X-Hub-Signature-256`; UAZAPI e Z-API pela chave no endereço (`?k=`).
- Páginas com `noindex`, `no-referrer` e sem permitir abrir dentro de outro site.
- Celular: o token e a chave da cifra só existem no QR code e no celular; a nuvem guarda o hash do token e repassa envelopes
  AES-256-GCM em memória (10 minutos). Desativar o celular no PC corta o acesso.
