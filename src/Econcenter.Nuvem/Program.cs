// =====================================================================
// Econcenter — Serviço na nuvem (Fase 6)
// Único pedaço fora da clínica. Não acessa o banco da clínica: o app da clínica publica
// o resultado do paciente e busca aqui o que chegou pelo WhatsApp.
//   • /r/{token}                      → resultado do paciente (pede o código de acesso; link com validade)
//   • /webhooks/whatsapp/{provedor}   → avisos do UAZAPI, Z-API e Meta (mensagens e status)
//   • /api/...                        → só para o app da clínica (cabeçalho X-Econ-Chave)
//   • /saude                          → monitoramento
// Configuração (variáveis de ambiente ou appsettings): Nuvem__ChaveApi, Nuvem__ChaveWebhook,
// Nuvem__MetaVerifyToken, Nuvem__MetaAppSecret, Nuvem__Pasta.
// =====================================================================
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Econcenter.Nuvem;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 40 * 1024 * 1024);
var cfg = builder.Configuration.GetSection("Nuvem");
var pasta = cfg["Pasta"] is { Length: > 0 } p ? p : Path.Combine(AppContext.BaseDirectory, "dados");
builder.Services.AddSingleton(new Armazem(pasta));
var app = builder.Build();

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
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
    ctx.Response.Headers["X-Frame-Options"] = "DENY";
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
    else if (!WebhooksWhatsApp.Igual(r.Query["k"].ToString(), cfg["ChaveWebhook"]))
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
});

app.MapGet("/r/{token}/arquivo/{i:int}", (string token, int i, HttpRequest r, Armazem armazem) =>
{
    var res = armazem.Ler(token);
    if (res is null || !res.Valido(DateTime.UtcNow) || !Liberado(r, res)) return Results.Redirect($"/r/{token}");
    return armazem.Pdf(res, i) is { } pdf ? Results.File(pdf, "application/pdf", res.Arquivos[i]) : Results.NotFound();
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
