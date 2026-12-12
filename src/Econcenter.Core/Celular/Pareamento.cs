using System.Text.RegularExpressions;

namespace Econcenter.Core.Celular;

/// <summary>
/// O QR code que autoriza o celular da Dra.: https://{PC}:8443/c?ca={impressão}#{token}.{chave}
///   • o que vem depois do "#" nunca sai do celular (token e chave da cifra);
///   • "ca" é a impressão digital (SHA-256) do certificado da clínica: o app Android baixa o certificado do PC
///     (http, porta 8480) e só confia nele se a impressão bater. Assim o app não precisa instalar certificado no Android.
/// Usado pelo PC (monta o QR) e pelo app Android (lê o QR) — o mesmo arquivo nos dois.
/// </summary>
public static partial class Pareamento
{
    public sealed record Leitura(string Base, string Token, string Chave, string? ImpressaoCa)
    {
        /// <summary>Endereço para abrir a página já autorizada (a página guarda o acesso e limpa o "#").</summary>
        public string EnderecoDaPagina(string? outraBase = null) => (outraBase ?? Base).TrimEnd('/') + "/c#" + Token + "." + Chave;
        /// <summary>Onde o PC entrega o certificado da clínica (mesmo computador, porta sem HTTPS).</summary>
        public string? EnderecoDoCertificado(int portaSimples = 8480) =>
            ImpressaoCa is null ? null : new UriBuilder(Base) { Scheme = "http", Port = portaSimples, Path = "/econcenter-clinica.crt" }.Uri.ToString();
    }

    /// <summary>Põe a impressão do certificado da clínica no endereço do QR (antes do "#").</summary>
    public static string ComImpressao(string endereco, string impressaoCa)
    {
        if (!Hex64().IsMatch(impressaoCa)) throw new ArgumentException("Impressão do certificado inválida.", nameof(impressaoCa));
        var i = endereco.IndexOf('#');
        if (i < 0) throw new ArgumentException("Endereço do celular sem a chave.", nameof(endereco));
        var antes = endereco[..i];
        return (antes.Contains('?') ? antes + "&" : antes + "?") + "ca=" + impressaoCa.ToLowerInvariant() + endereco[i..];
    }

    /// <summary>Lê o QR code. Null se não for um QR do Econcenter (o app avisa a Doutora).</summary>
    public static Leitura? Ler(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto) || !Uri.TryCreate(texto.Trim(), UriKind.Absolute, out var u)) return null;
        if (u.Scheme != Uri.UriSchemeHttps || u.AbsolutePath.TrimEnd('/') != "/c") return null;
        var m = Fragmento().Match(u.Fragment);
        if (!m.Success) return null;
        string? ca = null;
        foreach (var par in u.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
            if (par.StartsWith("ca=", StringComparison.Ordinal)) ca = par[3..].ToLowerInvariant();
        if (ca is not null && !Hex64().IsMatch(ca)) return null;
        var b = u.GetLeftPart(UriPartial.Authority);
        return new Leitura(b, m.Groups[1].Value, m.Groups[2].Value, ca);
    }

    /// <summary>SHA-256 do certificado (DER) em hexadecimal minúsculo — o mesmo que vai no QR.</summary>
    public static string Impressao(byte[] certificadoDer) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(certificadoDer)).ToLowerInvariant();

    [GeneratedRegex("^#([A-Za-z0-9_-]{40,100})\\.([A-Za-z0-9_-]{43})$")] private static partial Regex Fragmento();
    [GeneratedRegex("^[0-9a-fA-F]{64}$")] private static partial Regex Hex64();
}
