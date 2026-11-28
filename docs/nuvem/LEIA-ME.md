# Serviço na nuvem (Econcenter.Nuvem)

Único pedaço do sistema fora da clínica. **Não acessa o banco da clínica**: o programa da clínica publica o
resultado do paciente e busca aqui as respostas do WhatsApp.

| Endereço | Para quê |
|---|---|
| `GET /r/{token}` | Página do paciente: pede o código de acesso de 6 números e mostra os laudos para baixar |
| `POST /webhooks/whatsapp/{uazapi\|zapi\|meta}` | Avisos do provedor (mensagens recebidas e status entregue/lida) |
| `GET /webhooks/whatsapp/meta` | Verificação do webhook da Meta (`hub.challenge`) |
| `/api/...` | Só para o programa da clínica (cabeçalho `X-Econ-Chave`) |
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

## Segurança

- O link leva um token aleatório de 32 bytes; a nuvem guarda só o **hash** do token e do código.
- 5 códigos errados bloqueiam o link por 15 minutos.
- Webhooks: Meta conferida pela assinatura `X-Hub-Signature-256`; UAZAPI e Z-API pela chave no endereço (`?k=`).
- Páginas com `noindex`, `no-referrer` e sem permitir abrir dentro de outro site.
