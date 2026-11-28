using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Econcenter.Core.Dominio;

namespace Econcenter.Dados.WhatsApp;

/// <summary>Configuração do WhatsApp (Integrações). Os campos marcados como segredo vão cifrados no banco.</summary>
public sealed class ConfigWhatsApp
{
    public string Provedor { get; set; } = Core.Dominio.WhatsApp.Uazapi;
    public bool Habilitado { get; set; }
    public string? NumeroClinica { get; set; }
    // UAZAPI
    public string? Url { get; set; }
    public string? Instancia { get; set; }
    // Z-API
    public string? InstanceId { get; set; }
    // Meta
    public string? PhoneNumberId { get; set; }
    public string? WabaId { get; set; }
    public string? VerifyToken { get; set; }
    // Segredos
    public string? Token { get; set; }
    public string? AdminToken { get; set; }
    public string? ClientToken { get; set; }
    public string? AppSecret { get; set; }

    /// <summary>O que falta para conseguir enviar.</summary>
    public string? Falta() => Provedor switch
    {
        Core.Dominio.WhatsApp.Uazapi when string.IsNullOrWhiteSpace(Url) || string.IsNullOrWhiteSpace(Token) => "Preencha a URL do servidor e o token da instância (UAZAPI).",
        Core.Dominio.WhatsApp.Zapi when string.IsNullOrWhiteSpace(InstanceId) || string.IsNullOrWhiteSpace(Token) => "Preencha o ID e o token da instância (Z-API).",
        Core.Dominio.WhatsApp.Meta when string.IsNullOrWhiteSpace(PhoneNumberId) || string.IsNullOrWhiteSpace(Token) => "Preencha o ID do número de telefone e o token de acesso (Meta).",
        _ => null,
    };
}

/// <summary>Erro do provedor, com texto que a recepção entende.</summary>
public sealed class ErroWhatsApp(string mensagem) : Exception(mensagem);

/// <summary>Envio pelo WhatsApp. Retorna o id da mensagem no provedor (para acompanhar entregue/lida).</summary>
public interface IProvedorWhatsApp
{
    Task<string?> EnviarTextoAsync(string numero, string texto, CancellationToken ct = default);
    /// <summary>Modelo aprovado (só a API oficial usa; os outros mandam o texto pronto).</summary>
    Task<string?> EnviarModeloAsync(string numero, string? nomeModelo, IReadOnlyList<string> parametros, string textoPronto, CancellationToken ct = default);
    Task<string?> EnviarDocumentoAsync(string numero, byte[] arquivo, string nomeArquivo, string? legenda, CancellationToken ct = default);
    /// <summary>Confere a conexão. Retorna um texto curto ("Conectado").</summary>
    Task<string> TestarAsync(CancellationToken ct = default);
}

public static class ProvedoresWhatsApp
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(40) };

    public static IProvedorWhatsApp Criar(ConfigWhatsApp c, HttpClient? http = null)
    {
        if (c.Falta() is { } f) throw new ErroWhatsApp(f);
        var h = http ?? Http;
        return c.Provedor switch
        {
            Core.Dominio.WhatsApp.Uazapi => new Uazapi(h, c),
            Core.Dominio.WhatsApp.Zapi => new Zapi(h, c),
            Core.Dominio.WhatsApp.Meta => new MetaOficial(h, c),
            _ => throw new ErroWhatsApp("Escolha a ferramenta de WhatsApp em Integrações."),
        };
    }

    internal static async Task<JsonNode?> EnviarAsync(HttpClient http, HttpRequestMessage req, string provedor, CancellationToken ct)
    {
        HttpResponseMessage resp;
        try { resp = await http.SendAsync(req, ct); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new ErroWhatsApp($"Sem resposta do {provedor}. Confira a internet e o endereço em Integrações.");
        }
        using (resp)
        {
            var corpo = await resp.Content.ReadAsStringAsync(ct);
            JsonNode? json = null;
            try { json = string.IsNullOrWhiteSpace(corpo) ? null : JsonNode.Parse(corpo); } catch (JsonException) { }
            if (resp.IsSuccessStatusCode) return json;
            var erro = json is JsonObject o ? o["error"] : null;
            var detalhe = (erro is JsonObject e ? e["message"]?.ToString() : erro?.ToString()) ?? (json is JsonObject o2 ? o2["message"]?.ToString() : null);
            throw new ErroWhatsApp((int)resp.StatusCode switch
            {
                401 or 403 => $"O {provedor} recusou o token. Confira as chaves em Integrações.",
                404 => $"O {provedor} não achou a instância. Confira o endereço e o ID em Integrações.",
                _ => $"O {provedor} recusou o envio ({(int)resp.StatusCode})" + (string.IsNullOrWhiteSpace(detalhe) ? "." : $": {Curto(detalhe)}"),
            });
        }
    }

    internal static string Curto(string s) => s.Length > 160 ? s[..160] + "…" : s;

    /// <summary>Primeiro campo de id que existir na resposta.</summary>
    internal static string? Id(JsonNode? n, params string[] caminhos)
    {
        foreach (var c in caminhos)
        {
            var atual = n;
            foreach (var parte in c.Split('.'))
                atual = atual switch
                {
                    JsonArray a => int.TryParse(parte, out var i) && i < a.Count ? a[i] : null,
                    JsonObject o => o[parte],
                    _ => null,
                };
            if (atual is JsonValue v && v.ToString() is { Length: > 0 } s) return s;
        }
        return null;
    }
}

/// <summary>UAZAPI (v2): cabeçalho "token" da instância; /send/text, /send/media, /instance/status.</summary>
internal sealed class Uazapi(HttpClient http, ConfigWhatsApp c) : IProvedorWhatsApp
{
    private string Base => c.Url!.Trim().TrimEnd('/');

    private HttpRequestMessage Req(HttpMethod m, string caminho, object? corpo = null)
    {
        var r = new HttpRequestMessage(m, Base + caminho);
        r.Headers.Add("token", c.Token);
        if (corpo is not null) r.Content = JsonContent.Create(corpo);
        return r;
    }

    public async Task<string?> EnviarTextoAsync(string numero, string texto, CancellationToken ct = default) =>
        ProvedoresWhatsApp.Id(await ProvedoresWhatsApp.EnviarAsync(http, Req(HttpMethod.Post, "/send/text", new { number = numero, text = texto }), "UAZAPI", ct),
            "messageid", "id", "key.id", "message.messageid");

    public Task<string?> EnviarModeloAsync(string numero, string? nomeModelo, IReadOnlyList<string> parametros, string textoPronto, CancellationToken ct = default) =>
        EnviarTextoAsync(numero, textoPronto, ct);

    public async Task<string?> EnviarDocumentoAsync(string numero, byte[] arquivo, string nomeArquivo, string? legenda, CancellationToken ct = default) =>
        ProvedoresWhatsApp.Id(await ProvedoresWhatsApp.EnviarAsync(http, Req(HttpMethod.Post, "/send/media", new
        {
            number = numero, type = "document", file = Convert.ToBase64String(arquivo), docName = nomeArquivo, text = legenda ?? "",
        }), "UAZAPI", ct), "messageid", "id", "key.id", "message.messageid");

    public async Task<string> TestarAsync(CancellationToken ct = default)
    {
        var j = await ProvedoresWhatsApp.EnviarAsync(http, Req(HttpMethod.Get, "/instance/status"), "UAZAPI", ct);
        var st = ProvedoresWhatsApp.Id(j, "instance.status", "status", "state");
        return st is null ? "UAZAPI respondeu." : st is "connected" or "open" ? "Conectado" : $"Instância: {st} (abra o painel da UAZAPI e conecte o celular).";
    }
}

/// <summary>Z-API: https://api.z-api.io/instances/{id}/token/{token}/…, cabeçalho Client-Token.</summary>
internal sealed class Zapi(HttpClient http, ConfigWhatsApp c) : IProvedorWhatsApp
{
    private string Base => $"https://api.z-api.io/instances/{c.InstanceId!.Trim()}/token/{c.Token!.Trim()}";

    private HttpRequestMessage Req(HttpMethod m, string caminho, object? corpo = null)
    {
        var r = new HttpRequestMessage(m, Base + caminho);
        if (!string.IsNullOrWhiteSpace(c.ClientToken)) r.Headers.Add("Client-Token", c.ClientToken.Trim());
        if (corpo is not null) r.Content = JsonContent.Create(corpo);
        return r;
    }

    public async Task<string?> EnviarTextoAsync(string numero, string texto, CancellationToken ct = default) =>
        ProvedoresWhatsApp.Id(await ProvedoresWhatsApp.EnviarAsync(http, Req(HttpMethod.Post, "/send-text", new { phone = numero, message = texto }), "Z-API", ct),
            "messageId", "zaapId", "id");

    public Task<string?> EnviarModeloAsync(string numero, string? nomeModelo, IReadOnlyList<string> parametros, string textoPronto, CancellationToken ct = default) =>
        EnviarTextoAsync(numero, textoPronto, ct);

    public async Task<string?> EnviarDocumentoAsync(string numero, byte[] arquivo, string nomeArquivo, string? legenda, CancellationToken ct = default) =>
        ProvedoresWhatsApp.Id(await ProvedoresWhatsApp.EnviarAsync(http, Req(HttpMethod.Post, "/send-document/pdf", new
        {
            phone = numero, document = "data:application/pdf;base64," + Convert.ToBase64String(arquivo), fileName = Path.GetFileNameWithoutExtension(nomeArquivo),
            caption = legenda,
        }), "Z-API", ct), "messageId", "zaapId", "id");

    public async Task<string> TestarAsync(CancellationToken ct = default)
    {
        var j = await ProvedoresWhatsApp.EnviarAsync(http, Req(HttpMethod.Get, "/status"), "Z-API", ct);
        return ProvedoresWhatsApp.Id(j, "connected") == "true" ? "Conectado"
             : $"Instância desconectada{(ProvedoresWhatsApp.Id(j, "error") is { } e ? $": {e}" : "")} (abra o painel da Z-API e leia o QR Code).";
    }
}

/// <summary>API oficial (WhatsApp Cloud API da Meta), graph.facebook.com, token Bearer.</summary>
internal sealed class MetaOficial(HttpClient http, ConfigWhatsApp c) : IProvedorWhatsApp
{
    private const string Graph = "https://graph.facebook.com/v21.0";

    private HttpRequestMessage Req(HttpMethod m, string url, HttpContent? corpo = null)
    {
        var r = new HttpRequestMessage(m, url) { Content = corpo };
        r.Headers.Authorization = new AuthenticationHeaderValue("Bearer", c.Token!.Trim());
        return r;
    }

    private async Task<string?> Mensagem(object corpo, CancellationToken ct) =>
        ProvedoresWhatsApp.Id(await ProvedoresWhatsApp.EnviarAsync(http, Req(HttpMethod.Post, $"{Graph}/{c.PhoneNumberId!.Trim()}/messages", JsonContent.Create(corpo)), "WhatsApp (Meta)", ct),
            "messages.0.id");

    public Task<string?> EnviarTextoAsync(string numero, string texto, CancellationToken ct = default) =>
        Mensagem(new { messaging_product = "whatsapp", recipient_type = "individual", to = numero, type = "text", text = new { preview_url = true, body = texto } }, ct);

    /// <summary>Fora da janela de 24 h a Meta só aceita modelo aprovado; sem nome de modelo, manda texto.</summary>
    public Task<string?> EnviarModeloAsync(string numero, string? nomeModelo, IReadOnlyList<string> parametros, string textoPronto, CancellationToken ct = default) =>
        string.IsNullOrWhiteSpace(nomeModelo)
            ? EnviarTextoAsync(numero, textoPronto, ct)
            : Mensagem(new
            {
                messaging_product = "whatsapp", to = numero, type = "template",
                template = new
                {
                    name = nomeModelo.Trim(), language = new { code = "pt_BR" },
                    components = parametros.Count == 0 ? Array.Empty<object>()
                        : [new { type = "body", parameters = parametros.Select(p => new { type = "text", text = string.IsNullOrWhiteSpace(p) ? "-" : p }).ToArray() }],
                },
            }, ct);

    public async Task<string?> EnviarDocumentoAsync(string numero, byte[] arquivo, string nomeArquivo, string? legenda, CancellationToken ct = default)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("whatsapp"), "messaging_product");
        form.Add(new StringContent("application/pdf"), "type");
        var f = new ByteArrayContent(arquivo);
        f.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(f, "file", nomeArquivo);
        var up = await ProvedoresWhatsApp.EnviarAsync(http, Req(HttpMethod.Post, $"{Graph}/{c.PhoneNumberId!.Trim()}/media", form), "WhatsApp (Meta)", ct);
        var mediaId = ProvedoresWhatsApp.Id(up, "id") ?? throw new ErroWhatsApp("A Meta não devolveu o arquivo enviado.");
        return await Mensagem(new { messaging_product = "whatsapp", to = numero, type = "document", document = new { id = mediaId, filename = nomeArquivo, caption = legenda } }, ct);
    }

    public async Task<string> TestarAsync(CancellationToken ct = default)
    {
        var j = await ProvedoresWhatsApp.EnviarAsync(http, Req(HttpMethod.Get, $"{Graph}/{c.PhoneNumberId!.Trim()}?fields=display_phone_number,verified_name"), "WhatsApp (Meta)", ct);
        return $"Conectado: {ProvedoresWhatsApp.Id(j, "verified_name")} {ProvedoresWhatsApp.Id(j, "display_phone_number")}".Trim();
    }
}
