using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Econcenter.Core.Dominio;
using Econcenter.Dados.Repositorios;

namespace Econcenter.Dados.Nuvem;

/// <summary>Endereço e chave do serviço na nuvem (Integrações › Serviço na nuvem).</summary>
public sealed record ConfigNuvem(string? Url, string? Chave, string? ChaveWebhook)
{
    public bool Pronta => !string.IsNullOrWhiteSpace(Url) && !string.IsNullOrWhiteSpace(Chave);
    public string Base => (Url ?? "").Trim().TrimEnd('/');

    /// <summary>Endereço para colar no painel do provedor de WhatsApp.</summary>
    public string Webhook(string provedor) =>
        string.IsNullOrWhiteSpace(Url) ? "(preencha o endereço do serviço na nuvem)"
            : $"{Base}/webhooks/whatsapp/{provedor}" + (provedor == Core.Dominio.WhatsApp.Meta || string.IsNullOrWhiteSpace(ChaveWebhook) ? "" : $"?k={ChaveWebhook}");

    public static async Task<(ConfigNuvem Config, Integracao Linha)> LerAsync(BancoEconcenter banco, CancellationToken ct = default)
    {
        var i = await IntegracoesRepositorio.LerAsync(banco, "nuvem", ct);
        return (new ConfigNuvem(i.Texto("url"), i.Segredo("chave"), i.Segredo("chave_webhook")), i);
    }

    public static Task SalvarAsync(BancoEconcenter banco, Integracao atual, string? url, string? chave, string? chaveWebhook, CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(url) && (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u) || u.Scheme != "https"))
            throw new RegraNegocioException("O endereço do serviço na nuvem precisa começar com https://");
        return IntegracoesRepositorio.SalvarAsync(banco, atual, "econcenter", new JsonObject { ["url"] = url?.Trim() },
            new Dictionary<string, string?> { ["chave"] = chave, ["chave_webhook"] = chaveWebhook }, !string.IsNullOrWhiteSpace(url), ct);
    }
}

/// <summary>Conversa com o serviço na nuvem (Econcenter.Nuvem): o banco da clínica nunca fica exposto na internet.</summary>
public sealed class ClienteNuvem(ConfigNuvem config, HttpClient? http = null)
{
    private static readonly HttpClient Padrao = new() { Timeout = TimeSpan.FromSeconds(30) };
    private readonly HttpClient _http = http ?? Padrao;

    private HttpRequestMessage Req(HttpMethod m, string caminho, HttpContent? corpo = null)
    {
        if (!config.Pronta) throw new RegraNegocioException("Configure o serviço na nuvem em Integrações (endereço e chave).");
        var r = new HttpRequestMessage(m, config.Base + caminho) { Content = corpo };
        r.Headers.Add("X-Econ-Chave", config.Chave);
        return r;
    }

    private async Task<JsonNode?> Enviar(HttpRequestMessage req, CancellationToken ct)
    {
        HttpResponseMessage resp;
        try { resp = await _http.SendAsync(req, ct); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new RegraNegocioException("Sem resposta do serviço na nuvem. Confira a internet e o endereço em Integrações.");
        }
        using (resp)
        {
            if (resp.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
                throw new RegraNegocioException("O serviço na nuvem recusou a chave. Confira em Integrações.");
            if (!resp.IsSuccessStatusCode) throw new RegraNegocioException($"O serviço na nuvem respondeu com erro ({(int)resp.StatusCode}).");
            var s = await resp.Content.ReadAsStringAsync(ct);
            return string.IsNullOrWhiteSpace(s) ? null : JsonNode.Parse(s);
        }
    }

    public async Task<string> TestarAsync(CancellationToken ct = default)
    {
        var j = await Enviar(Req(HttpMethod.Get, "/api/saude"), ct);
        return j?["status"]?.GetValue<string>() == "ok" ? "Conectado" : "O serviço respondeu.";
    }

    /// <summary>Mensagens e status que chegaram pelos webhooks depois do cursor.</summary>
    public async Task<List<EventoRecebido>> EventosAsync(long depois, CancellationToken ct = default)
    {
        var j = await Enviar(Req(HttpMethod.Get, $"/api/whatsapp/eventos?depois={depois}"), ct) as JsonArray ?? [];
        return j.OfType<JsonObject>().Select(o => new EventoRecebido(
            o["seq"]?.GetValue<long>() ?? 0, o["tipo"]?.GetValue<string>() ?? "mensagem", o["id"]?.GetValue<string>(), o["telefone"]?.GetValue<string>(),
            o["texto"]?.GetValue<string>(), o["nome"]?.GetValue<string>(), o["em"]?.GetValue<DateTime>(), o["status"]?.GetValue<string>())).ToList();
    }

    /// <summary>Publica os PDFs do resultado com o hash do token e do código de acesso. Retorna o endereço que vai para o paciente.</summary>
    public async Task<string> PublicarAsync(string token, string codigo, DateTime expira, string primeiroNome, string titulo, string clinica, string? cidade,
                                            IReadOnlyList<(string Nome, byte[] Pdf)> arquivos, CancellationToken ct = default)
    {
        using var form = new MultipartFormDataContent
        {
            { new StringContent(token), "token" },
            { new StringContent(codigo), "codigo" },
            { new StringContent(expira.ToUniversalTime().ToString("O")), "expira" },
            { new StringContent(primeiroNome), "paciente" },
            { new StringContent(titulo), "titulo" },
            { new StringContent(clinica), "clinica" },
            { new StringContent(cidade ?? ""), "cidade" },
        };
        foreach (var (nome, pdf) in arquivos)
        {
            var f = new ByteArrayContent(pdf);
            f.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(f, "arquivos", nome);
        }
        var j = await Enviar(Req(HttpMethod.Post, "/api/resultados", form), ct);
        return j?["url"]?.GetValue<string>() ?? $"{config.Base}/r/{token}";
    }

    // ------------------------------------------------------------------ celular da Dra. (Parte 10): só envelopes cifrados

    /// <summary>Registra os celulares autorizados (hash do token). Devolve o último número do correio.</summary>
    public async Task<long> CanaisCelularAsync(IEnumerable<string> canais, CancellationToken ct = default)
    {
        var j = await Enviar(Req(HttpMethod.Put, "/api/celular/canais", JsonContent.Create(new { canais = canais.ToArray() })), ct);
        return j?["ultimo"]?.GetValue<long>() ?? 0;
    }

    /// <summary>Pedidos dos celulares depois do cursor; espera até <paramref name="esperarSeg"/> segundos chegar algo.</summary>
    public async Task<List<(long Seq, string Canal, string Blob, DateTime Em)>> PedidosCelularAsync(long depois, int esperarSeg, CancellationToken ct = default)
    {
        var j = await Enviar(Req(HttpMethod.Get, $"/api/celular/pedidos?depois={depois}&esperar={esperarSeg}"), ct) as JsonArray ?? [];
        return j.OfType<JsonObject>().Select(o => (o["seq"]!.GetValue<long>(), o["canal"]!.GetValue<string>(), o["blob"]!.GetValue<string>(),
                                                   o["em"]?.GetValue<DateTime>() ?? DateTime.UtcNow)).ToList();
    }

    /// <summary>Resposta (ou aviso) para um celular.</summary>
    public async Task ResponderCelularAsync(string canal, string blob, CancellationToken ct = default) =>
        await Enviar(Req(HttpMethod.Post, "/api/celular/respostas", JsonContent.Create(new { canal, blob })), ct);

    /// <summary>Tira o link do ar antes da validade.</summary>
    public async Task RevogarAsync(string token, CancellationToken ct = default) =>
        await Enviar(Req(HttpMethod.Post, "/api/resultados/revogar", JsonContent.Create(new { token })), ct);
}
