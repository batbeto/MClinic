using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using Econcenter.Core.Dominio;

namespace Econcenter.Dados.Assinatura;

/// <summary>Certificado A1/A3 visto no Windows (repositório "Pessoal" do usuário).</summary>
public sealed record CertificadoLocal(string Thumbprint, string Nome, string Emissor, DateTime Validade, bool IcpBrasil);

/// <summary>
/// Assinatura com certificado A1 (arquivo importado no Windows) ou A3 (token/cartão): o Windows pede o PIN quando precisa.
/// Gera o CMS destacado com SHA-256, horário da assinatura e o atributo signing-certificate-v2 (exigido no PAdES).
/// </summary>
public static class AssinadorCertificado
{
    /// <summary>Certificados com chave privada e ainda válidos (ICP-Brasil primeiro).</summary>
    public static List<CertificadoLocal> Listar()
    {
        using var loja = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        loja.Open(OpenFlags.ReadOnly);
        return loja.Certificates.Where(c => c.HasPrivateKey && c.NotAfter > DateTime.Now)
            .Select(c => new CertificadoLocal(c.Thumbprint, c.GetNameInfo(X509NameType.SimpleName, false), c.GetNameInfo(X509NameType.SimpleName, true),
                c.NotAfter, c.Issuer.Contains("ICP-Brasil", StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(c => c.IcpBrasil).ThenBy(c => c.Nome).ToList();
    }

    public static X509Certificate2 Achar(string? thumbprint)
    {
        if (string.IsNullOrWhiteSpace(thumbprint)) throw new RegraNegocioException("Escolha o certificado em Configurações › Assinatura.");
        using var loja = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        loja.Open(OpenFlags.ReadOnly);
        var c = loja.Certificates.Find(X509FindType.FindByThumbprint, thumbprint.Trim(), false).FirstOrDefault(x => x.HasPrivateKey)
                ?? throw new RegraNegocioException("O certificado da médica não está neste computador. Assine no computador dela (ou conecte o token).");
        if (c.NotAfter < DateTime.Now) throw new RegraNegocioException($"O certificado venceu em {c.NotAfter:dd/MM/yyyy}.");
        return c;
    }

    /// <summary>CMS destacado (assina os bytes do ByteRange). silencioso = false deixa o Windows pedir o PIN do token.</summary>
    public static byte[] Cms(X509Certificate2 cert, byte[] dados, bool silencioso = false)
    {
        var cms = new SignedCms(new ContentInfo(dados), detached: true);
        var signer = new CmsSigner(SubjectIdentifierType.IssuerAndSerialNumber, cert)
        {
            DigestAlgorithm = new Oid("2.16.840.1.101.3.4.2.1"),   // SHA-256
            IncludeOption = X509IncludeOption.WholeChain,
        };
        signer.SignedAttributes.Add(new Pkcs9SigningTime(DateTime.UtcNow));
        signer.SignedAttributes.Add(new AsnEncodedData("1.2.840.113549.1.9.16.2.47", SigningCertificateV2(cert)));
        try { cms.ComputeSignature(signer, silencioso); }
        catch (CryptographicException ex)
        {
            throw new RegraNegocioException("O Windows não conseguiu assinar com o certificado (PIN errado ou token desconectado?). " + ex.Message);
        }
        return cms.Encode();
    }

    /// <summary>SigningCertificateV2 ::= SEQUENCE { certs SEQUENCE OF ESSCertIDv2 { certHash (SHA-256) } } — RFC 5035.</summary>
    private static byte[] SigningCertificateV2(X509Certificate2 cert)
    {
        var w = new AsnWriter(AsnEncodingRules.DER);
        using (w.PushSequence())
        using (w.PushSequence())
        using (w.PushSequence())
            w.WriteOctetString(SHA256.HashData(cert.RawData));
        return w.Encode();
    }
}
