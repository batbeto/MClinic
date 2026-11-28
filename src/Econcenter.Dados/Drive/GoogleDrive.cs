using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Econcenter.Core.Dominio;
using Econcenter.Dados.Repositorios;

namespace Econcenter.Dados.Drive;

/// <summary>Integrações › Google Drive (conta Google com OAuth de aplicativo de computador).</summary>
public sealed class ConfigDrive
{
    public string? ClientId { get; set; }
    public string? ClientSecret { get; set; }
    public string? RefreshToken { get; set; }
    public string? PastaId { get; set; }
    /// <summary>"paciente" (Paciente / Data e exame), "ano" (Ano / Mês / Paciente) ou "exame" (Exame / Ano / Paciente).</summary>
    public string Organizacao { get; set; } = "paciente";
    public bool CopiarLaudos { get; set; } = true;
    public string? Conta { get; set; }

    public bool Conectado => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(RefreshToken) && !string.IsNullOrWhiteSpace(PastaId);
}

/// <summary>
/// Google Drive pela API (v3). A autorização usa o fluxo de aplicativo de computador: abre o navegador na tela do Google
/// e recebe a resposta em http://127.0.0.1 (porta livre), com PKCE. Fica guardado só o refresh token, cifrado.
/// Alternativa sem API: apontar a pasta de arquivos/cópias para uma pasta espelhada pelo Google Drive para computador.
/// </summary>
public sealed class GoogleDrive(ConfigDrive config, HttpClient? http = null)
{
    private const string Tipo = "google_drive";
    private const string Escopo = "https://www.googleapis.com/auth/drive";
    private static readonly HttpClient Padrao = new() { Timeout = TimeSpan.FromMinutes(10) };
    private readonly HttpClient _http = http ?? Padrao;
    private string? _token;
    private DateTime _tokenAte;

    // ------------------------------------------------------------------ configuração

    public static async Task<(ConfigDrive Config, Integracao Linha)> ConfigAsync(BancoEconcenter banco, CancellationToken ct = default)
    {
        var i = await IntegracoesRepositorio.LerAsync(banco, Tipo, ct);
        return (new ConfigDrive
        {
            ClientId = i.Texto("client_id"), PastaId = i.Texto("pasta_id"), Organizacao = i.Texto("organizacao") ?? "paciente",
            CopiarLaudos = i.Config["copiar_laudos"]?.GetValue<bool>() ?? true, Conta = i.Texto("conta"),
            ClientSecret = i.Segredo("client_secret"), RefreshToken = i.Segredo("refresh_token"),
        }, i);
    }

    public static Task SalvarAsync(BancoEconcenter banco, Integracao atual, ConfigDrive c, CancellationToken ct = default) =>
        IntegracoesRepositorio.SalvarAsync(banco, atual, "oauth", new JsonObject
        {
            ["client_id"] = c.ClientId?.Trim(), ["pasta_id"] = c.PastaId?.Trim(), ["organizacao"] = c.Organizacao, ["copiar_laudos"] = c.CopiarLaudos,
            ["conta"] = c.Conta,
        }, new Dictionary<string, string?> { ["client_secret"] = c.ClientSecret, ["refresh_token"] = c.RefreshToken }, c.Conectado, ct);

    // ------------------------------------------------------------------ autorização (uma vez)

    /// <summary>
    /// Abre a tela do Google no navegador e espera a autorização (até 5 minutos). Retorna o refresh token e o e-mail da conta.
    /// </summary>
    public static async Task<(string RefreshToken, string? Conta)> AutorizarAsync(string clientId, string clientSecret, Action<string> abrirNavegador,
                                                                                  HttpClient? http = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret))
            throw new RegraNegocioException("Preencha o ID do cliente e a chave secreta (Google Cloud Console › Credenciais › App para computador).");
        var porta = PortaLivre();
        var redirect = $"http://127.0.0.1:{porta}/";
        var verificador = Base64Url(RandomNumberGenerator.GetBytes(32));
        var desafio = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verificador)));
        var estado = Base64Url(RandomNumberGenerator.GetBytes(16));
        using var ouvinte = new HttpListener();
        ouvinte.Prefixes.Add(redirect);
        ouvinte.Start();
        abrirNavegador("https://accounts.google.com/o/oauth2/v2/auth?" + string.Join("&", new Dictionary<string, string>
        {
            ["client_id"] = clientId.Trim(), ["redirect_uri"] = redirect, ["response_type"] = "code", ["scope"] = Escopo + " email",
            ["code_challenge"] = desafio, ["code_challenge_method"] = "S256", ["access_type"] = "offline", ["prompt"] = "consent", ["state"] = estado,
        }.Select(kv => $"{kv.Key}={Uri.EscapeDataString(kv.Value)}")));

        using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(TimeSpan.FromMinutes(5));
        HttpListenerContext ctx;
        try { ctx = await ouvinte.GetContextAsync().WaitAsync(limite.Token); }
        catch (OperationCanceledException) { throw new RegraNegocioException("A autorização do Google não foi concluída a tempo. Tente de novo."); }
        var q = ctx.Request.QueryString;
        var ok = q["code"] is not null && q["state"] == estado;
        var html = Encoding.UTF8.GetBytes(ok
            ? "<html><meta charset='utf-8'><body style='font-family:Segoe UI;padding:40px'><h2>Pronto!</h2><p>Pode fechar esta janela e voltar ao sistema.</p></body></html>"
            : "<html><meta charset='utf-8'><body style='font-family:Segoe UI;padding:40px'><h2>Não autorizado</h2><p>Volte ao sistema e tente de novo.</p></body></html>");
        ctx.Response.ContentType = "text/html; charset=utf-8";
        await ctx.Response.OutputStream.WriteAsync(html, ct);
        ctx.Response.Close();
        if (!ok) throw new RegraNegocioException(q["error"] == "access_denied" ? "A autorização foi recusada na tela do Google." : "Resposta do Google inválida. Tente de novo.");

        var resp = await (http ?? Padrao).PostAsync("https://oauth2.googleapis.com/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["code"] = q["code"]!, ["client_id"] = clientId.Trim(), ["client_secret"] = clientSecret.Trim(), ["redirect_uri"] = redirect,
            ["grant_type"] = "authorization_code", ["code_verifier"] = verificador,
        }), ct);
        var j = JsonNode.Parse(await resp.Content.ReadAsStringAsync(ct));
        if (!resp.IsSuccessStatusCode || j?["refresh_token"]?.GetValue<string>() is not { } refresh)
            throw new RegraNegocioException("O Google não devolveu a autorização. Confira o ID do cliente e a chave secreta.");
        string? conta = null;
        if (j["id_token"]?.GetValue<string>() is { } idt && idt.Split('.') is [_, var corpo, _])
            conta = JsonNode.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(Preencher(corpo.Replace('-', '+').Replace('_', '/')))))?["email"]?.GetValue<string>();
        return (refresh, conta);
    }

    private static string Preencher(string b64) => b64 + new string('=', (4 - b64.Length % 4) % 4);
    private static string Base64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static int PortaLivre()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var p = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return p;
    }

    // ------------------------------------------------------------------ uso

    private async Task<string> TokenAsync(CancellationToken ct)
    {
        if (_token is not null && DateTime.UtcNow < _tokenAte) return _token;
        if (!config.Conectado) throw new RegraNegocioException("Conecte o Google Drive em Integrações.");
        var resp = await _http.PostAsync("https://oauth2.googleapis.com/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = config.ClientId!.Trim(), ["client_secret"] = config.ClientSecret ?? "", ["refresh_token"] = config.RefreshToken!,
            ["grant_type"] = "refresh_token",
        }), ct);
        var j = JsonNode.Parse(await resp.Content.ReadAsStringAsync(ct));
        if (!resp.IsSuccessStatusCode || j?["access_token"]?.GetValue<string>() is not { } t)
            throw new RegraNegocioException("O Google recusou a conexão do Drive. Entre de novo com a conta Google em Integrações.");
        (_token, _tokenAte) = (t, DateTime.UtcNow.AddSeconds((j["expires_in"]?.GetValue<int>() ?? 3600) - 120));
        return t;
    }

    private async Task<JsonNode?> Chamar(HttpMethod m, string url, HttpContent? corpo, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(m, url) { Content = corpo };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await TokenAsync(ct));
        using var resp = await _http.SendAsync(req, ct);
        var s = await resp.Content.ReadAsStringAsync(ct);
        if (resp.StatusCode == HttpStatusCode.NotFound) throw new RegraNegocioException("Pasta do Drive não encontrada. Confira o ID da pasta em Integrações.");
        if (!resp.IsSuccessStatusCode) throw new RegraNegocioException($"O Google Drive recusou ({(int)resp.StatusCode}).");
        return string.IsNullOrWhiteSpace(s) ? null : JsonNode.Parse(s);
    }

    /// <summary>"Testar conexão": lê o nome da pasta principal.</summary>
    public async Task<string> TestarAsync(CancellationToken ct = default)
    {
        var j = await Chamar(HttpMethod.Get, $"https://www.googleapis.com/drive/v3/files/{Uri.EscapeDataString(config.PastaId!)}?fields=name&supportsAllDrives=true", null, ct);
        return $"Conectado à pasta \"{j?["name"]}\"";
    }

    /// <summary>Acha (ou cria) a subpasta pelo nome dentro da pasta pai.</summary>
    private async Task<string> PastaAsync(string pai, string nome, CancellationToken ct)
    {
        var q = $"name = '{nome.Replace("\\", "\\\\").Replace("'", "\\'")}' and '{pai}' in parents and mimeType = 'application/vnd.google-apps.folder' and trashed = false";
        var j = await Chamar(HttpMethod.Get, $"https://www.googleapis.com/drive/v3/files?q={Uri.EscapeDataString(q)}&fields=files(id)&supportsAllDrives=true&includeItemsFromAllDrives=true", null, ct);
        if (j?["files"]?[0]?["id"]?.GetValue<string>() is { } id) return id;
        var novo = await Chamar(HttpMethod.Post, "https://www.googleapis.com/drive/v3/files?supportsAllDrives=true&fields=id",
            JsonContent.Create(new { name = nome, mimeType = "application/vnd.google-apps.folder", parents = new[] { pai } }), ct);
        return novo?["id"]?.GetValue<string>() ?? throw new RegraNegocioException("Não deu para criar a pasta no Drive.");
    }

    /// <summary>Envia um arquivo para a pasta principal / subpastas (criadas se faltarem), com upload retomável.</summary>
    public async Task EnviarAsync(Stream conteudo, string nome, string tipo, IReadOnlyList<string> subpastas, CancellationToken ct = default)
    {
        var pai = config.PastaId!;
        foreach (var s in subpastas.Where(s => !string.IsNullOrWhiteSpace(s))) pai = await PastaAsync(pai, s.Trim(), ct);
        using var inicio = new HttpRequestMessage(HttpMethod.Post, "https://www.googleapis.com/upload/drive/v3/files?uploadType=resumable&supportsAllDrives=true")
        {
            Content = JsonContent.Create(new { name = nome, parents = new[] { pai } }),
        };
        inicio.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await TokenAsync(ct));
        inicio.Headers.Add("X-Upload-Content-Type", tipo);
        using var r1 = await _http.SendAsync(inicio, ct);
        if (!r1.IsSuccessStatusCode || r1.Headers.Location is not { } destino) throw new RegraNegocioException($"O Google Drive não aceitou o envio ({(int)r1.StatusCode}).");
        using var envio = new HttpRequestMessage(HttpMethod.Put, destino) { Content = new StreamContent(conteudo) };
        envio.Content.Headers.ContentType = new MediaTypeHeaderValue(tipo);
        using var r2 = await _http.SendAsync(envio, ct);
        if (!r2.IsSuccessStatusCode) throw new RegraNegocioException($"O envio ao Google Drive falhou ({(int)r2.StatusCode}).");
    }

    /// <summary>Subpastas do laudo conforme "Como organizar as pastas".</summary>
    public static IReadOnlyList<string> PastasDoLaudo(string organizacao, string paciente, DateTime data, string exame) => organizacao switch
    {
        "ano" => ["Pacientes", data.ToString("yyyy"), data.ToString("MM"), paciente],
        "exame" => ["Pacientes", exame, data.ToString("yyyy"), paciente],
        _ => ["Pacientes", paciente, $"{data:yyyy-MM-dd} {exame}"],
    };
}
