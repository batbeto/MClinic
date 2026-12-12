using System.Security.Cryptography;
using System.Text;

namespace Econcenter.Dados.Celular;

/// <summary>
/// Cifra de ponta a ponta entre a clínica e o celular da Dra. (Parte 10): AES-256-GCM com a chave do celular.
/// A nuvem só guarda e repassa o envelope; sem a chave não lê nada. O mesmo formato do navegador (WebCrypto):
/// envelope = base64url( nonce (12) | texto cifrado | tag (16) ).
/// </summary>
public static class CifraCelular
{
    /// <summary>Chave nova (32 bytes) para um celular.</summary>
    public static byte[] NovaChave() => RandomNumberGenerator.GetBytes(32);

    /// <summary>Token novo do celular (43 caracteres). Só o hash fica no banco e na nuvem.</summary>
    public static string NovoToken() => B64(RandomNumberGenerator.GetBytes(32));

    /// <summary>Hash do token (o "canal" do celular na nuvem): SHA-256 em hexadecimal minúsculo, igual ao da nuvem.</summary>
    public static string Canal(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    public static string Cifrar(byte[] chave, string texto)
    {
        var claro = Encoding.UTF8.GetBytes(texto);
        var saida = new byte[12 + claro.Length + 16];
        RandomNumberGenerator.Fill(saida.AsSpan(0, 12));
        using var aes = new AesGcm(chave, 16);
        aes.Encrypt(saida.AsSpan(0, 12), claro, saida.AsSpan(12, claro.Length), saida.AsSpan(12 + claro.Length, 16));
        return B64(saida);
    }

    /// <summary>Abre o envelope. Chave errada ou envelope mexido → InvalidDataException (nada é aceito pela metade).</summary>
    public static string Decifrar(byte[] chave, string envelope)
    {
        byte[] b;
        try { b = DeB64(envelope); } catch (FormatException) { throw new InvalidDataException("Envelope do celular inválido."); }
        if (b.Length < 28) throw new InvalidDataException("Envelope do celular inválido.");
        var claro = new byte[b.Length - 28];
        try
        {
            using var aes = new AesGcm(chave, 16);
            aes.Decrypt(b.AsSpan(0, 12), b.AsSpan(12, claro.Length), b.AsSpan(b.Length - 16), claro);
        }
        catch (CryptographicException) { throw new InvalidDataException("Envelope do celular não confere (chave errada ou alterado no caminho)."); }
        return Encoding.UTF8.GetString(claro);
    }

    public static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static byte[] DeB64(string s)
    {
        s = s.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(s + new string('=', (4 - s.Length % 4) % 4));
    }
}
