using System.Security.Cryptography;

namespace Econcenter.Core.Seguranca;

/// <summary>
/// Hash de senha dos usuários e da senha técnica.
/// Formato: pbkdf2-sha256$iteracoes$salt_base64$hash_base64
/// Nunca guardar senha em texto no banco.
/// </summary>
public static class HashSenha
{
    private const string Algoritmo = "pbkdf2-sha256";
    private const int Iteracoes = 210_000;   // recomendação OWASP para PBKDF2-HMAC-SHA256
    private const int TamanhoSalt = 16;
    private const int TamanhoHash = 32;

    public static string Gerar(string senha)
    {
        ArgumentException.ThrowIfNullOrEmpty(senha);
        var salt = RandomNumberGenerator.GetBytes(TamanhoSalt);
        var hash = Rfc2898DeriveBytes.Pbkdf2(senha, salt, Iteracoes, HashAlgorithmName.SHA256, TamanhoHash);
        return $"{Algoritmo}${Iteracoes}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public static bool Conferir(string senha, string? armazenado)
    {
        if (string.IsNullOrEmpty(senha) || string.IsNullOrEmpty(armazenado)) return false;
        var partes = armazenado.Split('$');
        if (partes.Length != 4 || partes[0] != Algoritmo || !int.TryParse(partes[1], out var iter)) return false;
        try
        {
            var salt = Convert.FromBase64String(partes[2]);
            var esperado = Convert.FromBase64String(partes[3]);
            var calculado = Rfc2898DeriveBytes.Pbkdf2(senha, salt, iter, HashAlgorithmName.SHA256, esperado.Length);
            return CryptographicOperations.FixedTimeEquals(calculado, esperado);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>Senha aleatória forte para o usuário do banco (gerada pelo Implantador).</summary>
    public static string GerarSenhaBanco(int tamanho = 24)
    {
        const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";
        return RandomNumberGenerator.GetString(chars, tamanho);
    }
}
