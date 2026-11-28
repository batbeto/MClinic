using System.Net;

namespace Econcenter.Nuvem;

/// <summary>Página do paciente (protótipo Portal.dc.html): pede o código de acesso e mostra os laudos para baixar.</summary>
public static class PaginaResultado
{
    private const string Estilo = """
        <style>
        body{margin:0;font-family:Inter,system-ui,"Segoe UI",sans-serif;color:#12302F;background:#F4F7F7}
        main{max-width:440px;margin:0 auto;padding:24px 16px;display:flex;flex-direction:column;gap:16px}
        .card{background:#fff;border:1px solid #DDE5E4;border-radius:14px;padding:20px;display:flex;flex-direction:column;gap:14px}
        .topo{display:flex;align-items:center;gap:10px}.logo{width:40px;height:40px;border-radius:8px;background:#0F3B3A;color:#fff;display:flex;align-items:center;justify-content:center;font-weight:700}
        h1{margin:0;font-size:24px}.sub{color:#4F6463;font-size:14px}
        .btn{display:block;text-align:center;padding:14px;border-radius:10px;background:#0B6B6A;color:#fff;text-decoration:none;font-weight:600;font-size:16px;border:0;width:100%;cursor:pointer;font-family:inherit}
        .btn2{display:block;text-align:center;padding:13px;border-radius:10px;border:1px solid #B9CCCB;color:#0F3B3A;text-decoration:none;font-weight:600;font-size:16px;background:#fff}
        input{font-size:26px;letter-spacing:.3em;text-align:center;padding:12px;border:1px solid #B9CCCB;border-radius:10px;width:100%;box-sizing:border-box;font-family:inherit}
        .erro{background:#FDF1E3;color:#7A3A06;border-radius:8px;padding:10px 12px;font-size:14px}
        .rodape{font-size:12px;color:#4F6463;text-align:center}
        </style>
        """;

    private static string H(string? s) => WebUtility.HtmlEncode(s ?? "");

    private static string Pagina(string titulo, string corpo) => $"""
        <!doctype html><html lang="pt-BR"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
        <meta name="robots" content="noindex,nofollow"><title>{H(titulo)}</title>{Estilo}</head><body><main>{corpo}
        <div class="rodape">Acesso protegido por código. Não compartilhe este link.</div></main></body></html>
        """;

    private static string Topo(Resultado r) => $"""
        <div class="topo"><div class="logo" aria-hidden="true">{H(r.Clinica.Length > 0 ? r.Clinica[..1].ToUpperInvariant() : "C")}</div>
        <div><strong>{H(r.Clinica)}</strong>{(string.IsNullOrWhiteSpace(r.Cidade) ? "" : $"<div class=\"sub\">{H(r.Cidade)}</div>")}</div></div>
        """;

    public static string Invalido() => Pagina("Resultado indisponível", """
        <div class="card"><h1>Link indisponível</h1><p class="sub">Este link venceu ou não existe. Peça um novo para a clínica pelo WhatsApp.</p></div>
        """);

    public static string PedirCodigo(Resultado r, string? erro) => Pagina("Resultado do exame", $"""
        <div class="card">{Topo(r)}
        <div><div class="sub">Olá, {H(r.Paciente)}</div><h1>{H(r.Titulo)}</h1></div>
        <form method="post" style="display:flex;flex-direction:column;gap:12px">
        <label for="c" style="font-weight:600">Código de acesso (veio na mensagem do WhatsApp)</label>
        <input id="c" name="codigo" inputmode="numeric" autocomplete="one-time-code" maxlength="7" required autofocus>
        {(erro is null ? "" : $"<div class=\"erro\" role=\"alert\">{H(erro)}</div>")}
        <button class="btn" type="submit">Ver resultado</button></form></div>
        """);

    public static string Ver(Resultado r, string token) => Pagina("Resultado do exame", $"""
        <div class="card">{Topo(r)}
        <div><div class="sub">Olá, {H(r.Paciente)}</div><h1>{H(r.Titulo)}</h1>
        <div class="sub">{r.PublicadoEm.ToLocalTime():dd/MM/yyyy} · disponível até {r.Expira.ToLocalTime():dd/MM/yyyy}</div></div>
        {string.Concat(r.Arquivos.Select((a, i) => $"<a class=\"btn\" href=\"/r/{WebUtility.UrlEncode(token)}/arquivo/{i}\">Baixar {H(Path.GetFileNameWithoutExtension(a))} (PDF)</a>"))}
        <a class="btn2" href="https://wa.me/?text={WebUtility.UrlEncode("Meu resultado de exame: ")}" onclick="{Compartilhar}">Enviar para meu médico</a>
        </div>
        """);

    /// <summary>No celular abre o "compartilhar" do aparelho com o link (o médico também precisa do código).</summary>
    private const string Compartilhar = "if(navigator.share){navigator.share({title:document.title,url:location.href});return false}";
}
