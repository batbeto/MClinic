using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Nodes;
using Econcenter.Dados.Repositorios;

namespace Econcenter.Dados.Celular;

/// <summary>
/// Celular no Wi-Fi da clínica (sem nuvem): o navegador do celular só libera microfone e cifra em HTTPS, então a clínica tem
/// uma "autoridade" própria (criada uma vez, guardada em econ.configuracoes com a chave cifrada pelo CofreSegredos) e cada PC
/// aberto emite o seu certificado com ela. O celular instala a autoridade UMA vez e passa a confiar em todos os PCs da clínica.
/// </summary>
public static class CertificadoLocal
{
    public const string Chave = "celular.wifi.ca";

    /// <summary>A autoridade da clínica (com a chave privada). Cria na primeira vez; dois PCs ao mesmo tempo ficam com a mesma.</summary>
    public static async Task<X509Certificate2> AutoridadeAsync(BancoEconcenter banco, CancellationToken ct = default)
    {
        if (await LerAsync(banco, ct) is { } ca) return ca;
        using var chave = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var req = new CertificateRequest("CN=Econcenter - clinica (celular no Wi-Fi), O=Econcenter", chave, HashAlgorithmName.SHA256);
        req.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
        req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        req.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(req.PublicKey, false));
        using var nova = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(10));
        var valor = new JsonObject
        {
            ["cert"] = Convert.ToBase64String(nova.RawData),
            ["chave"] = Convert.ToBase64String(banco.Cofre.Cifrar(Convert.ToBase64String(chave.ExportPkcs8PrivateKey()))),
        }.ToJsonString();
        await using (var con = await banco.AbrirAsync(ct))
            await Sql.ExecAsync(con, null, "INSERT INTO econ.configuracoes (chave, valor, descricao) SELECT @k, @v, @d WHERE NOT EXISTS (SELECT 1 FROM econ.configuracoes WHERE chave = @k)",
                ct, ("k", Chave), ("v", valor), ("d", "Celular no Wi-Fi da clínica: autoridade de certificado (chave cifrada)"));
        return await LerAsync(banco, ct) ?? throw new Core.Dominio.RegraNegocioException("Não consegui guardar o certificado do celular.");
    }

    private static async Task<X509Certificate2?> LerAsync(BancoEconcenter banco, CancellationToken ct)
    {
        var cfg = await ConfiguracoesRepositorio.ObterAsync(banco, ct);
        if (!cfg.TryGetValue(Chave, out var v) || string.IsNullOrEmpty(v)) return null;
        var j = JsonNode.Parse(v)!;
        using var pub = X509CertificateLoader.LoadCertificate(Convert.FromBase64String(j["cert"]!.GetValue<string>()));
        using var ec = ECDsa.Create();
        ec.ImportPkcs8PrivateKey(Convert.FromBase64String(banco.Cofre.Decifrar(Convert.FromBase64String(j["chave"]!.GetValue<string>()))), out _);
        return pub.CopyWithPrivateKey(ec);
    }

    /// <summary>O certificado deste PC (nome, nome.local e os IPs da rede), assinado pela autoridade. Novo a cada abertura.</summary>
    public static X509Certificate2 Servidor(X509Certificate2 ca, string nome, IEnumerable<IPAddress> ips)
    {
        using var chave = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var req = new CertificateRequest($"CN={nome}", chave, HashAlgorithmName.SHA256);
        req.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
        req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        req.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(ca, true, false));
        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName(nome); san.AddDnsName(nome + ".local"); san.AddDnsName("localhost");
        foreach (var ip in ips) san.AddIpAddress(ip);
        san.AddIpAddress(IPAddress.Loopback);
        req.CertificateExtensions.Add(san.Build());
        using var emitido = req.Create(ca, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(365), RandomNumberGenerator.GetBytes(16));
        using var comChave = emitido.CopyWithPrivateKey(chave);
        // no Windows o SslStream quer a chave num contêiner: passa pelo PFX
        return X509CertificateLoader.LoadPkcs12(comChave.Export(X509ContentType.Pfx), null, X509KeyStorageFlags.Exportable);
    }

    /// <summary>IPv4 da rede local deste PC (Wi-Fi/cabo ligados; sem loopback nem endereço automático 169.254).</summary>
    public static List<IPAddress> IpsDaRede() =>
        System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up
                        && n.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses.Select(u => u.Address))
            .Where(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !a.ToString().StartsWith("169.254.") && !IPAddress.IsLoopback(a))
            .Distinct().ToList();
}
