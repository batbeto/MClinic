using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Econcenter.Core.Dominio;
using Econcenter.Dados.Repositorios;

namespace Econcenter.Dados.Assinatura;

/// <summary>Integrações › Assinatura digital (certificado ICP-Brasil em nuvem).</summary>
public sealed class ConfigAssinatura
{
    /// <summary>"nuvem" (PSC: VIDaaS/BirdID), "certificado" (A1/A3 instalado no Windows) ou "nenhuma" (assinatura à mão).</summary>
    public string Modo { get; set; } = "nenhuma";
    /// <summary>Impressão digital do certificado A1/A3 (fica no computador da médica).</summary>
    public string? Thumbprint { get; set; }
    /// <summary>"vidaas" ou "birdid".</summary>
    public string Provedor { get; set; } = "vidaas";
    public string? Url { get; set; }
    public string? ClientId { get; set; }
    public string? ClientSecret { get; set; }
    /// <summary>CPF da médica (vem preenchido na hora de assinar).</summary>
    public string? Cpf { get; set; }
    public bool Habilitada { get; set; }

    public static readonly (string Valor, string Rotulo, string Url)[] Provedores =
    [
        ("vidaas", "VIDaaS (Valid)", "https://certificado.vidaas.com.br"),
        ("birdid", "BirdID (Soluti)", "https://api.birdid.com.br"),
    ];

    public string Base => (string.IsNullOrWhiteSpace(Url) ? Provedores.FirstOrDefault(p => p.Valor == Provedor).Url : Url)?.Trim().TrimEnd('/') ?? "";
    public bool Pronta => Habilitada && Modo == "nuvem" && !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret);
    public bool Digital => Habilitada && Modo is "nuvem" or "certificado";
}

/// <summary>
/// PSC em nuvem no padrão do ITI (API de assinatura dos prestadores de serviço de confiança: VIDaaS, BirdID):
/// a médica informa o CPF e o código de 6 números do app do certificado (OTP) → token de sessão de assinatura →
/// o PSC assina o SHA-256 e devolve o CMS. O sistema nunca vê a chave privada.
/// </summary>
public sealed class ClientePsc(ConfigAssinatura config, HttpClient? http = null)
{
    private const string OidSha256 = "2.16.840.1.101.3.4.2.1";
    private static readonly HttpClient Padrao = new() { Timeout = TimeSpan.FromSeconds(60) };
    private readonly HttpClient _http = http ?? Padrao;

    public static async Task<(ConfigAssinatura Config, Integracao Linha)> ConfigAsync(BancoEconcenter banco, CancellationToken ct = default)
    {
        var i = await IntegracoesRepositorio.LerAsync(banco, "assinatura", ct);
        return (new ConfigAssinatura
        {
            Modo = i.Texto("modo") ?? "nenhuma", Thumbprint = i.Texto("thumbprint"),
            Provedor = i.Provedor is { Length: > 0 } p ? p : "vidaas", Url = i.Texto("url"), ClientId = i.Texto("client_id"), Cpf = i.Texto("cpf"),
            ClientSecret = i.Segredo("client_secret"), Habilitada = i.Habilitada,
        }, i);
    }

    public static Task SalvarAsync(BancoEconcenter banco, Integracao atual, ConfigAssinatura c, CancellationToken ct = default) =>
        IntegracoesRepositorio.SalvarAsync(banco, atual, c.Provedor, new JsonObject
        {
            ["modo"] = c.Modo, ["thumbprint"] = c.Thumbprint?.Trim(),
            ["url"] = c.Url?.Trim(), ["client_id"] = c.ClientId?.Trim(), ["cpf"] = new string((c.Cpf ?? "").Where(char.IsDigit).ToArray()),
        }, new Dictionary<string, string?> { ["client_secret"] = c.ClientSecret }, c.Modo != "nenhuma", ct);

    /// <summary>Abre a sessão de assinatura com CPF + código do app (válida por alguns minutos).</summary>
    public async Task<string> SessaoAsync(string cpf, string codigo, CancellationToken ct = default)
    {
        var doc = new string((cpf ?? "").Where(char.IsDigit).ToArray());
        var otp = new string((codigo ?? "").Where(char.IsDigit).ToArray());
        if (doc.Length != 11) throw new RegraNegocioException("Digite o CPF da médica (11 números).");
        if (otp.Length is < 6 or > 8) throw new RegraNegocioException("Digite o código que aparece no app do certificado.");
        HttpResponseMessage resp;
        try
        {
            resp = await _http.PostAsync($"{config.Base}/v0/oauth/token", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "password", ["client_id"] = config.ClientId ?? "", ["client_secret"] = config.ClientSecret ?? "",
                ["username"] = doc, ["password"] = otp, ["scope"] = "signature_session", ["lifetime"] = "900",
            }), ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new RegraNegocioException("Sem resposta do provedor da assinatura. Confira a internet.");
        }
        using (resp)
        {
            var j = JsonNode.Parse(await resp.Content.ReadAsStringAsync(ct) is { Length: > 0 } s ? s : "{}");
            if (resp.IsSuccessStatusCode && j?["access_token"]?.GetValue<string>() is { } t) return t;
            throw new RegraNegocioException((int)resp.StatusCode is 400 or 401
                ? "CPF ou código do app recusado. Gere um código novo no app do certificado e tente de novo."
                : $"O provedor da assinatura recusou ({(int)resp.StatusCode}).");
        }
    }

    /// <summary>Pede ao PSC o CMS (assinatura destacada) do SHA-256.</summary>
    public async Task<byte[]> AssinarHashAsync(string token, byte[] hash, string alias, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{config.Base}/v0/oauth/signature")
        {
            Content = JsonContent.Create(new
            {
                hashes = new[] { new { id = "1", alias, hash = Convert.ToBase64String(hash), hash_algorithm = OidSha256, signature_format = "CMS" } },
            }),
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var resp = await _http.SendAsync(req, ct);
        var j = JsonNode.Parse(await resp.Content.ReadAsStringAsync(ct) is { Length: > 0 } s ? s : "{}");
        if (!resp.IsSuccessStatusCode) throw new RegraNegocioException($"O provedor não assinou ({(int)resp.StatusCode}). Abra a sessão de novo.");
        var raw = j?["signatures"]?[0]?["raw_signature"]?.GetValue<string>() ?? throw new RegraNegocioException("O provedor não devolveu a assinatura.");
        return Convert.FromBase64String(raw);
    }
}
