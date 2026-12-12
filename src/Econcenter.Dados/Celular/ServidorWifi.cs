using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Econcenter.Core.Celular;
using Econcenter.Core.Voz;
using Econcenter.Dados.Repositorios;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Econcenter.Dados.Celular;

/// <summary>
/// O celular da Dra. no Wi-Fi da clínica, sem serviço na nuvem: cada PC com o programa aberto serve a MESMA página do celular
/// (https://IP:8443/c) e atende ali mesmo os pedidos cifrados (o mesmo correio e a mesma ponte da nuvem, só que neste PC).
/// Em http://IP:8480/ fica a página para instalar o certificado da clínica no celular (uma vez).
/// O celular guarda os endereços dos PCs abertos e muda sozinho para outro se este fechar.
/// </summary>
public sealed class ServidorWifi(BancoEconcenter banco, Func<string, string?> arquivoGrande, int portaSegura = ServidorWifi.PortaSegura, int portaSimples = ServidorWifi.PortaSimples) : IAsyncDisposable
{
    public const int PortaSegura = 8443, PortaSimples = 8480;
    public const string PrefixoEndereco = "celular.wifi.pc.";
    private readonly Correio _correio = new();
    private WebApplication? _app;
    private PonteCelularLaco? _ponte;
    private CancellationTokenSource? _cts;
    private List<string> _ips = [];

    public string Situacao => _app is null ? "Desligado" : _ponte?.Situacao ?? "Ligando…";
    /// <summary>Endereço da página do celular neste PC (vai no QR code; nunca aparece escrito na tela).</summary>
    public string? Endereco => _ips.Count > 0 ? $"https://{_ips[0]}:{portaSegura}" : null;
    /// <summary>Página de instalar o certificado (http, para o celular baixar antes de confiar).</summary>
    public string? EnderecoCertificado => _ips.Count > 0 ? $"http://{_ips[0]}:{portaSimples}/" : null;
    /// <summary>Impressão digital do certificado da clínica: vai no QR de autorizar, para o app Android confiar só nele.</summary>
    public string? ImpressaoCa { get; private set; }
    /// <summary>O app Android (Econcenter-Celular.apk, instalado junto com o programa): baixar pelo Wi-Fi da clínica.</summary>
    public string? EnderecoApp => _ips.Count > 0 && File.Exists(ArquivoApp) ? $"http://{_ips[0]}:{portaSimples}/{NomeApp}" : null;
    public const string NomeApp = "econcenter-celular.apk";
    /// <summary>Onde o instalador põe o APK (pasta do programa). Fora dela, nada é servido.</summary>
    public static string ArquivoApp => Path.Combine(AppContext.BaseDirectory, "Econcenter-Celular.apk");

    public async Task IniciarAsync(CancellationToken ct = default)
    {
        if (_app is not null) return;
        var ips = CertificadoLocal.IpsDaRede();
        if (ips.Count == 0) return;   // sem rede local agora
        using var ca = await CertificadoLocal.AutoridadeAsync(banco, ct);
        var cert = CertificadoLocal.Servidor(ca, Environment.MachineName, ips);
        var caDer = ca.RawData;
        ImpressaoCa = Pareamento.Impressao(caDer);

        var b = WebApplication.CreateSlimBuilder();
        b.Logging.ClearProviders();
        b.WebHost.ConfigureKestrel(k =>
        {
            k.ListenAnyIP(portaSegura, l => l.UseHttps(cert));
            k.ListenAnyIP(portaSimples);
            k.Limits.MaxRequestBodySize = Correio.MaxPedido + 4096;
        });
        var app = b.Build();
        app.Use(async (ctx, next) =>
        {
            var h = ctx.Response.Headers;
            h["X-Content-Type-Options"] = "nosniff"; h["Referrer-Policy"] = "no-referrer"; h["X-Frame-Options"] = "DENY";
            // na porta sem HTTPS só a página do certificado
            if (!ctx.Request.IsHttps && ctx.Request.Path != "/" && ctx.Request.Path != "/econcenter-clinica.crt" && ctx.Request.Path != "/" + NomeApp) { ctx.Response.StatusCode = 404; return; }
            await next();
        });
        app.MapGet("/", (HttpContext ctx) => ctx.Request.IsHttps ? Results.Redirect("/c") : Results.Content(PaginaCertificado(File.Exists(ArquivoApp)), "text/html; charset=utf-8"));
        app.MapGet("/econcenter-clinica.crt", () => Results.File(caDer, "application/x-x509-ca-cert", "econcenter-clinica.crt"));
        app.MapGet("/" + NomeApp, () => File.Exists(ArquivoApp)
            ? Results.File(ArquivoApp, "application/vnd.android.package-archive", "Econcenter-Celular.apk")
            : Results.NotFound());
        app.MapGet("/c", (HttpResponse resp) =>
        {
            resp.Headers["Content-Security-Policy"] = "default-src 'none'; script-src 'self' 'unsafe-inline' 'wasm-unsafe-eval'; style-src 'unsafe-inline' https://fonts.googleapis.com; " +
                "font-src https://fonts.gstatic.com; img-src 'self' data: blob:; connect-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";
            resp.Headers["Cache-Control"] = "no-store";
            return Results.Content(Embutido("Celular.celular.html") is { } p ? Encoding.UTF8.GetString(p) : "<p>Página do celular ausente.</p>", "text/html; charset=utf-8");
        });
        string? CanalDo(HttpRequest r) => r.Headers["X-Econ-Celular"].ToString() is { Length: >= 40 and <= 100 } t ? Hash(t) : null;
        app.MapPost("/c/api/pedido", async (HttpRequest r) =>
        {
            if (CanalDo(r) is not { } canal || !_correio.Autorizado(canal)) return Results.StatusCode(401);
            JsonNode? j = null;
            try { j = await JsonNode.ParseAsync(r.Body); } catch (System.Text.Json.JsonException) { }
            var seq = _correio.Pedir(canal, j?["blob"]?.GetValue<string>() ?? "", DateTime.UtcNow);
            return seq is null ? Results.BadRequest() : Results.Ok(new { seq });
        });
        app.MapGet("/c/api/respostas", async (HttpRequest r, long depois, int? esperar, CancellationToken rct) =>
        {
            if (CanalDo(r) is not { } canal || !_correio.Autorizado(canal)) return Results.StatusCode(401);
            var itens = depois < 0 ? [] : await _correio.RespostasAsync(canal, depois, TimeSpan.FromSeconds(Math.Clamp(esperar ?? 0, 0, 25)), rct);
            return Results.Ok(new { itens = itens.Select(i => new { seq = i.Seq, blob = i.Blob }), ultimo = _correio.Ultimo, clinica = true });
        });
        app.MapGet("/c/voz/{nome}", (string nome, string? c, HttpResponse resp) =>
        {
            if (c is null || !_correio.Autorizado(c)) return Results.StatusCode(401);
            resp.Headers["Cache-Control"] = "private, max-age=31536000, immutable";
            var tipo = nome.EndsWith(".mjs") ? "text/javascript" : nome.EndsWith(".wasm") ? "application/wasm" : nome.EndsWith(".json") ? "application/json" : "application/octet-stream";
            if (PacoteDora.Grande(nome) is not null)
                return arquivoGrande(nome) is { } caminho ? Results.File(caminho, tipo, enableRangeProcessing: true) : Results.StatusCode(503);   // o PC ainda baixa a voz
            return nome is "ort-wasm-simd-threaded.mjs" or "lexico.json" or "pf_dora.bin" && Embutido("Celular.voz." + nome) is { } p ? Results.Bytes(p, tipo) : Results.NotFound();
        });
        await app.StartAsync(ct);
        (_app, _ips, _cts) = (app, ips.Select(i => i.ToString()).ToList(), new CancellationTokenSource());
        await RegistrarAsync(ct);
        _ponte = new PonteCelularLaco(banco, null, _correio);
        _ponte.Iniciar();
        var tok = _cts.Token;
        _ = Task.Run(async () =>   // a cada minuto: "este PC continua aberto" (o celular escolhe entre os abertos)
        {
            using var t = new PeriodicTimer(TimeSpan.FromMinutes(1));
            while (await t.WaitForNextTickAsync(tok)) { try { await RegistrarAsync(tok); } catch (Exception ex) when (ex is Npgsql.NpgsqlException or IOException) { } }
        }, tok);
    }

    private Task RegistrarAsync(CancellationToken ct) => ConfiguracoesRepositorio.SalvarAsync(banco, new Dictionary<string, string>
    {
        [PrefixoEndereco + banco.Estacao.ToUpperInvariant()] = new JsonObject
        {
            ["enderecos"] = new JsonArray([.. _ips.Select(i => (JsonNode)$"https://{i}:{portaSegura}"), (JsonNode)$"https://{Environment.MachineName}.local:{portaSegura}"]),
            ["em"] = DateTime.UtcNow.ToString("O"),
        }.ToJsonString(),
    }, ct);

    /// <summary>Endereços dos PCs abertos agora (os que avisaram nos últimos 3 minutos), para o celular trocar se este fechar.</summary>
    public static async Task<List<string>> AbertosAsync(BancoEconcenter banco, CancellationToken ct = default) =>
        (await ConfiguracoesRepositorio.ObterAsync(banco, ct))
            .Where(kv => kv.Key.StartsWith(PrefixoEndereco) && kv.Value is not null)
            .Select(kv => { try { return JsonNode.Parse(kv.Value!); } catch (System.Text.Json.JsonException) { return null; } })
            .Where(j => j?["em"] is { } em && DateTime.TryParse(em.GetValue<string>(), null, System.Globalization.DateTimeStyles.RoundtripKind, out var d) && DateTime.UtcNow - d.ToUniversalTime() < TimeSpan.FromMinutes(3))
            .SelectMany(j => (j!["enderecos"] as JsonArray ?? []).Select(e => e!.GetValue<string>())).Distinct().ToList();

    private static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).ToLowerInvariant();

    private static byte[]? Embutido(string nome)
    {
        using var s = typeof(ServidorWifi).Assembly.GetManifestResourceStream(nome);
        if (s is null) return null;
        using var m = new MemoryStream(); s.CopyTo(m); return m.ToArray();
    }

    private static string PaginaCertificado(bool temApp)
    {
        const string topo = """
            <!doctype html><html lang="pt-BR"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><meta name="robots" content="noindex">
            <title>Celular da Dra.</title><style>body{font:16px/1.5 system-ui,sans-serif;max-width:560px;margin:0 auto;padding:18px;color:#12302F}
            a.b{display:block;text-align:center;background:#0B6B6A;color:#fff;padding:14px;border-radius:12px;font-weight:700;text-decoration:none;margin:14px 0}
            li{margin:6px 0} details{margin-top:22px} summary{cursor:pointer;color:#0B6B6A;font-weight:600}</style></head><body>
            <h1 style="font-size:22px">Celular da Dra. no Wi-Fi da clínica</h1>
            """;
        const string app = """
            <p>Instale o app <b>Econcenter</b> (Android 10 ou mais novo):</p>
            <a class="b" href="/econcenter-celular.apk">1. Baixar o app</a>
            <ol start="2"><li>Abra o arquivo baixado. Se o Android pedir, toque em <b>Configurações</b> → <b>Permitir desta fonte</b> e volte.</li>
            <li>Toque em <b>Instalar</b> e depois em <b>Abrir</b>.</li>
            <li>No computador (Integrações → Celular da Dra.), toque em <b>Autorizar e mostrar o QR code</b> e leia com o app.</li></ol>
            <p style="color:#5E6E6D;font-size:14px">Com o app não precisa instalar certificado: ele confere sozinho que está falando com um computador da clínica.</p>
            """;
        const string certificado = """
            <p>Uma vez só, para o celular confiar nos computadores da clínica:</p>
            <a class="b" href="/econcenter-clinica.crt">1. Baixar o certificado da clínica</a>
            <ol start="2"><li>Abra <b>Configurações</b> do celular e procure por <b>certificado</b> (no Samsung: Segurança e privacidade → Mais configurações → Instalar do armazenamento).</li>
            <li>Toque em <b>Certificado CA</b> → <b>Instalar mesmo assim</b> → escolha <b>econcenter-clinica.crt</b> em Downloads.</li>
            <li>Volte ao computador e leia o QR code do celular (Integrações → Celular da Dra.).</li></ol>
            <p style="color:#5E6E6D;font-size:14px">O certificado só vale para os computadores desta clínica. Para tirar: Configurações → Segurança → Credenciais do usuário.</p>
            """;
        return topo + (temApp ? app + "<details><summary>Usar sem o app, pelo Chrome</summary>" + certificado + "</details>" : certificado) + "</body></html>";
    }

    public async ValueTask DisposeAsync()
    {
        if (_cts is not null) { await _cts.CancelAsync(); _cts.Dispose(); _cts = null; }
        if (_ponte is not null) { await _ponte.DisposeAsync(); _ponte = null; }
        if (_app is not null) { await _app.StopAsync(); await _app.DisposeAsync(); _app = null; }
    }
}
