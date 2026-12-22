// =====================================================================
// Econcenter — Serviço na nuvem (Fase 6)
// Único pedaço fora da clínica. Não acessa o banco da clínica: o app da clínica publica
// o resultado do paciente e busca aqui o que chegou pelo WhatsApp.
//   • /r/{token}                      → resultado do paciente (pede o código de acesso; link com validade)
//   • /webhooks/whatsapp/{provedor}   → avisos do UAZAPI, Z-API e Meta (mensagens e status)
//   • /api/...                        → só para o app da clínica (cabeçalho X-Econ-Chave)
//   • /c                              → celular da Dra. (Marina, Parte 10): página + correio cifrado de ponta a ponta
//   • /saude                          → monitoramento
// Configuração (variáveis de ambiente ou appsettings): Nuvem__ChaveApi, Nuvem__ChaveWebhook,
// Nuvem__MetaVerifyToken, Nuvem__MetaAppSecret, Nuvem__Pasta.
// =====================================================================
using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using System.Text.Json.Nodes;
using Econcenter.Nuvem;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 40 * 1024 * 1024);
var cfg = builder.Configuration.GetSection("Nuvem");
var pasta = cfg["Pasta"] is { Length: > 0 } p ? p : Path.Combine(AppContext.BaseDirectory, "dados");
builder.Services.AddSingleton(new Armazem(pasta));
builder.Services.AddSingleton<Correio>();
// Limite por IP (revisão de segurança, 12/12/2026): código de acesso do resultado, pedidos e voz do celular
static RateLimitPartition<string> PorIp(HttpContext c, int limite) => RateLimitPartition.GetFixedWindowLimiter(
    c.Connection.RemoteIpAddress?.ToString() ?? "?", _ => new FixedWindowRateLimiterOptions { PermitLimit = limite, Window = TimeSpan.FromMinutes(1) });
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("codigo", c => PorIp(c, 10));
    o.AddPolicy("celular", c => PorIp(c, 240));
    o.AddPolicy("voz", c => PorIp(c, 30));
});
var app = builder.Build();
// Atrás do proxy HTTPS (Caddy/Nginx na mesma máquina): IP e https verdadeiros do visitante, para o limite por IP e os links
app.UseForwardedHeaders(new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto });
app.UseRateLimiter();

var chaveApi = cfg["ChaveApi"];
if (string.IsNullOrWhiteSpace(chaveApi) || chaveApi.Length < 24)
    app.Logger.LogWarning("Nuvem:ChaveApi ausente ou curta (mínimo 24 caracteres): a API da clínica fica fechada.");

bool Autorizado(HttpRequest r) => chaveApi is { Length: >= 24 } && WebhooksWhatsApp.Igual(r.Headers["X-Econ-Chave"].ToString(), chaveApi);

// Cookie de acesso ao resultado (depois do código certo): HMAC do token com a chave da API
string Selo(string tokenHash, long exp) =>
    Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(chaveApi ?? "sem-chave"), Encoding.UTF8.GetBytes($"{tokenHash}|{exp}"))).ToLowerInvariant();

bool Liberado(HttpRequest r, Resultado res)
{
    var c = r.Cookies["econ_r"];
    if (c is null || c.Split('.') is not [var expTxt, var sig] || !long.TryParse(expTxt, out var exp)) return false;
    return exp > DateTimeOffset.UtcNow.ToUnixTimeSeconds() && WebhooksWhatsApp.Igual(sig, Selo(res.TokenHash, exp));
}

app.Use(async (ctx, next) =>
{
    var h = ctx.Response.Headers;
    h["X-Content-Type-Options"] = "nosniff";
    h["Referrer-Policy"] = "no-referrer";
    h["X-Frame-Options"] = "DENY";
    h["Strict-Transport-Security"] = "max-age=31536000; includeSubDomains";
    h["Permissions-Policy"] = "camera=(), geolocation=(), payment=(), usb=(), microphone=(self)";
    ctx.Response.OnStarting(() =>
    {
        // páginas sem política própria (resultado do paciente, erros): só o necessário; /c define a dela
        if (!h.ContainsKey("Content-Security-Policy"))
            h["Content-Security-Policy"] = "default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; img-src 'self' data:; " +
                                           "form-action 'self'; base-uri 'none'; frame-ancestors 'none'";
        // resultado do paciente: nada em cache (computador ou celular compartilhado)
        if (ctx.Request.Path.StartsWithSegments("/r")) h["Cache-Control"] = "no-store";
        return Task.CompletedTask;
    });
    await next();
});

app.MapGet("/saude", () => Results.Ok(new { status = "ok", servico = "econcenter-nuvem", em = DateTimeOffset.UtcNow }));

// ------------------------------------------------------------------ WhatsApp
// Meta: verificação do webhook (GET com hub.challenge)
app.MapGet("/webhooks/whatsapp/meta", (HttpRequest r) =>
    r.Query["hub.mode"] == "subscribe" && WebhooksWhatsApp.Igual(r.Query["hub.verify_token"].ToString(), cfg["MetaVerifyToken"])
        ? Results.Text(r.Query["hub.challenge"].ToString())
        : Results.StatusCode(403));

app.MapPost("/webhooks/whatsapp/{provedor}", async (string provedor, HttpRequest r, Armazem armazem) =>
{
    if (provedor is not ("uazapi" or "zapi" or "meta")) return Results.NotFound();
    using var ms = new MemoryStream();
    await r.Body.CopyToAsync(ms);
    var corpo = ms.ToArray();
    if (provedor == "meta")
    {
        if (!WebhooksWhatsApp.AssinaturaMetaValida(r.Headers["X-Hub-Signature-256"], corpo, cfg["MetaAppSecret"])) return Results.StatusCode(401);
    }
    else if (cfg["ChaveWebhook"] is not { Length: >= 16 } chaveHook || !WebhooksWhatsApp.Igual(r.Query["k"].ToString(), chaveHook))   // sem chave forte, recusa tudo
        return Results.StatusCode(401);
    JsonNode? json = null;
    try { json = JsonNode.Parse(corpo); } catch (System.Text.Json.JsonException) { }
    armazem.Guardar(WebhooksWhatsApp.Ler(provedor, json));
    return Results.Ok();
});

// ------------------------------------------------------------------ API da clínica
app.MapGet("/api/saude", (HttpRequest r) => Autorizado(r) ? Results.Ok(new { status = "ok" }) : Results.StatusCode(401));

app.MapGet("/api/whatsapp/eventos", (HttpRequest r, long depois, Armazem armazem) =>
    Autorizado(r) ? Results.Ok(armazem.Depois(depois)) : Results.StatusCode(401));

app.MapPost("/api/resultados", async (HttpRequest r, Armazem armazem) =>
{
    if (!Autorizado(r)) return Results.StatusCode(401);
    var f = await r.ReadFormAsync();
    var token = f["token"].ToString();
    var codigo = new string(f["codigo"].ToString().Where(char.IsDigit).ToArray());
    if (token.Length < 32 || codigo.Length != 6 || !DateTime.TryParse(f["expira"], null, System.Globalization.DateTimeStyles.RoundtripKind, out var expira))
        return Results.BadRequest(new { erro = "token, código (6 números) e validade são obrigatórios" });
    var arquivos = new List<(string, byte[])>();
    foreach (var a in f.Files.Where(a => a.Name == "arquivos"))
    {
        using var s = new MemoryStream();
        await a.CopyToAsync(s);
        if (s.Length < 5 || Encoding.ASCII.GetString(s.ToArray(), 0, 4) != "%PDF") return Results.BadRequest(new { erro = "só PDF" });
        arquivos.Add((Path.GetFileName(a.FileName), s.ToArray()));
    }
    if (arquivos.Count == 0) return Results.BadRequest(new { erro = "nenhum PDF" });
    armazem.Publicar(new Resultado
    {
        TokenHash = Armazem.Hash(token), CodigoHash = Armazem.Hash(token + "|" + codigo), Expira = expira.ToUniversalTime(),
        Paciente = f["paciente"].ToString(), Titulo = f["titulo"].ToString(), Clinica = f["clinica"].ToString(), Cidade = f["cidade"].ToString(),
        PublicadoEm = DateTime.UtcNow,
    }, arquivos);
    return Results.Ok(new { url = $"{r.Scheme}://{r.Host}/r/{token}" });
});

app.MapPost("/api/resultados/revogar", async (HttpRequest r, Armazem armazem) =>
{
    if (!Autorizado(r)) return Results.StatusCode(401);
    var j = await JsonNode.ParseAsync(r.Body);
    if (armazem.Ler(j?["token"]?.GetValue<string>() ?? "") is { } res) { res.Revogado = true; armazem.Salvar(res); }
    return Results.Ok();
});

// ------------------------------------------------------------------ página do paciente
app.MapGet("/r/{token}", (string token, HttpRequest r, Armazem armazem) =>
{
    var res = armazem.Ler(token);
    if (res is null || !res.Valido(DateTime.UtcNow)) return Results.Content(PaginaResultado.Invalido(), "text/html; charset=utf-8", statusCode: 404);
    return Liberado(r, res)
        ? Results.Content(PaginaResultado.Ver(res, token), "text/html; charset=utf-8")
        : Results.Content(PaginaResultado.PedirCodigo(res, null), "text/html; charset=utf-8");
});

app.MapPost("/r/{token}", async (string token, HttpRequest r, HttpResponse resp, Armazem armazem) =>
{
    var res = armazem.Ler(token);
    if (res is null || !res.Valido(DateTime.UtcNow)) return Results.Content(PaginaResultado.Invalido(), "text/html; charset=utf-8", statusCode: 404);
    if (res.BloqueadoAte > DateTime.UtcNow)
        return Results.Content(PaginaResultado.PedirCodigo(res, "Muitas tentativas. Espere 15 minutos e tente de novo."), "text/html; charset=utf-8");
    var f = await r.ReadFormAsync();
    var codigo = new string(f["codigo"].ToString().Where(char.IsDigit).ToArray());
    if (!WebhooksWhatsApp.Igual(Armazem.Hash(token + "|" + codigo), res.CodigoHash))
    {
        res.Tentativas++;
        if (res.Tentativas >= 5) (res.BloqueadoAte, res.Tentativas) = (DateTime.UtcNow.AddMinutes(15), 0);
        armazem.Salvar(res);
        return Results.Content(PaginaResultado.PedirCodigo(res, "Código errado. Confira os 6 números da mensagem."), "text/html; charset=utf-8");
    }
    (res.Tentativas, res.Acessos) = (0, res.Acessos + 1);
    armazem.Salvar(res);
    var exp = DateTimeOffset.UtcNow.AddHours(2).ToUnixTimeSeconds();
    resp.Cookies.Append("econ_r", $"{exp}.{Selo(res.TokenHash, exp)}", new CookieOptions
    {
        HttpOnly = true, Secure = true, SameSite = SameSiteMode.Lax, Path = $"/r/{token}", MaxAge = TimeSpan.FromHours(2),
    });
    return Results.Redirect($"/r/{token}");
}).RequireRateLimiting("codigo");

app.MapGet("/r/{token}/arquivo/{i:int}", (string token, int i, HttpRequest r, Armazem armazem) =>
{
    var res = armazem.Ler(token);
    if (res is null || !res.Valido(DateTime.UtcNow) || !Liberado(r, res)) return Results.Redirect($"/r/{token}");
    return armazem.Pdf(res, i) is { } pdf ? Results.File(pdf, "application/pdf", res.Arquivos[i]) : Results.NotFound();
});

// ------------------------------------------------------------------ celular da Dra. (Marina, Parte 10)
// O celular e a clínica cifram tudo com a chave do celular (AES-256-GCM); aqui só passam envelopes que a nuvem não lê.
// O celular se identifica pelo token (X-Econ-Celular); a nuvem só conhece o hash dele, registrado pela clínica.
string? CanalDo(HttpRequest r) => r.Headers["X-Econ-Celular"].ToString() is { Length: >= 40 and <= 100 } t ? Armazem.Hash(t) : null;
static TimeSpan Espera(int? s) => TimeSpan.FromSeconds(Math.Clamp(s ?? 0, 0, 25));

app.MapPut("/api/celular/canais", async (HttpRequest r, Correio correio) =>
{
    if (!Autorizado(r)) return Results.StatusCode(401);
    var j = await JsonNode.ParseAsync(r.Body);
    correio.Canais((j?["canais"] as JsonArray ?? []).Select(x => x?.GetValue<string>() ?? ""));
    return Results.Ok(new { ultimo = correio.Ultimo });
});

app.MapGet("/api/celular/pedidos", async (HttpRequest r, long depois, int? esperar, Correio correio, CancellationToken ct) =>
    Autorizado(r) ? Results.Ok(await correio.PedidosAsync(depois, Espera(esperar), ct)) : Results.StatusCode(401));

app.MapPost("/api/celular/respostas", async (HttpRequest r, Correio correio) =>
{
    if (!Autorizado(r)) return Results.StatusCode(401);
    var j = await JsonNode.ParseAsync(r.Body);
    var seq = correio.Responder(j?["canal"]?.GetValue<string>() ?? "", j?["blob"]?.GetValue<string>() ?? "", DateTime.UtcNow);
    return seq is null ? Results.NotFound() : Results.Ok(new { seq });
});

app.MapGet("/c", (HttpResponse resp) =>
{
    resp.Headers["Content-Security-Policy"] = "default-src 'none'; script-src 'self' 'unsafe-inline' 'wasm-unsafe-eval'; style-src 'unsafe-inline' https://fonts.googleapis.com; " +
        "font-src https://fonts.gstatic.com; img-src 'self' data: blob:; connect-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";
    resp.Headers["Cache-Control"] = "no-store";
    return Results.Content(PaginaCelular.Html, "text/html; charset=utf-8");
});

// A voz da Dora no celular (Parte 08): o modelo e o motor (baixados uma vez de endereços fixos, SHA-256 conferido) e os
// arquivos pequenos que vão no serviço. Só para celular autorizado (?c= hash do token, que a nuvem já conhece).
app.MapGet("/c/voz/{nome}", (string nome, string? c, Correio correio, HttpResponse resp) =>
{
    if (c is null || !correio.Autorizado(c)) return Results.StatusCode(401);
    resp.Headers["Cache-Control"] = "private, max-age=31536000, immutable";
    var tipo = nome.EndsWith(".mjs") ? "text/javascript" : nome.EndsWith(".wasm") ? "application/wasm" : nome.EndsWith(".json") ? "application/json" : "application/octet-stream";
    if (Econcenter.Core.Voz.PacoteDora.Grande(nome) is { } grande)
    {
        var pastaVoz = Path.Combine(pasta, "voz");
        if (Econcenter.Core.Voz.PacoteDora.Tem(pastaVoz, grande)) return Results.File(Path.Combine(pastaVoz, grande.Nome), tipo, enableRangeProcessing: true);
        VozNaNuvem.Baixar(pastaVoz);
        resp.Headers["Retry-After"] = "60";
        return Results.StatusCode(503);   // baixando: o celular usa a voz do aparelho e tenta depois
    }
    return VozNaNuvem.Pequeno(nome) is { } bytes ? Results.Bytes(bytes, tipo) : Results.NotFound();
}).RequireRateLimiting("voz");

app.MapPost("/c/api/pedido", async (HttpRequest r, Correio correio) =>
{
    if (CanalDo(r) is not { } canal || !correio.Autorizado(canal)) return Results.StatusCode(401);
    JsonNode? j = null;
    try { j = await JsonNode.ParseAsync(r.Body); } catch (System.Text.Json.JsonException) { }
    var seq = correio.Pedir(canal, j?["blob"]?.GetValue<string>() ?? "", DateTime.UtcNow);
    return seq is null ? Results.BadRequest(new { erro = "pedido recusado" }) : Results.Ok(new { seq });
}).RequireRateLimiting("celular");

app.MapGet("/c/api/respostas", async (HttpRequest r, long depois, int? esperar, Correio correio, CancellationToken ct) =>
{
    if (CanalDo(r) is not { } canal || !correio.Autorizado(canal)) return Results.StatusCode(401);
    var itens = depois < 0 ? new List<Envelope>() : await correio.RespostasAsync(canal, depois, Espera(esperar), ct);
    return Results.Ok(new { itens = itens.Select(i => new { seq = i.Seq, blob = i.Blob }), ultimo = correio.Ultimo, clinica = correio.ClinicaOnline(DateTime.UtcNow) });
});

// Limpeza diária do que venceu
_ = Task.Run(async () =>
{
    using var t = new PeriodicTimer(TimeSpan.FromHours(24));
    do { try { app.Services.GetRequiredService<Armazem>().Limpar(DateTime.UtcNow); } catch (IOException) { } }
    while (await t.WaitForNextTickAsync());
});

app.Run();

public partial class Program;
