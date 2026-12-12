using System.Security.Cryptography;

namespace Biblioteca.Base.Seguranca;

/// <summary>
/// Hash de senha com PBKDF2-HMAC-SHA256 (210.000 iterações, recomendação OWASP).
/// Formato guardado: pbkdf2-sha256$iteracoes$salt_base64$hash_base64. Nunca guarde senha em texto.
/// Origem: Econcenter.
/// </summary>
public static class HashSenha
{
    private const string Algoritmo = "pbkdf2-sha256";
    public const int IteracoesPadrao = 210_000;

    public static string Gerar(string senha, int iteracoes = IteracoesPadrao)
    {
        ArgumentException.ThrowIfNullOrEmpty(senha);
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(senha, salt, iteracoes, HashAlgorithmName.SHA256, 32);
        return $"{Algoritmo}${iteracoes}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    /// <summary>Compara em tempo constante. Formato inválido = false (nunca exceção).</summary>
    public static bool Conferir(string senha, string? armazenado)
    {
        if (string.IsNullOrEmpty(senha) || string.IsNullOrEmpty(armazenado)) return false;
        var p = armazenado.Split('$');
        if (p.Length != 4 || p[0] != Algoritmo || !int.TryParse(p[1], out var iter) || iter < 1) return false;
        try
        {
            var esperado = Convert.FromBase64String(p[3]);
            var calculado = Rfc2898DeriveBytes.Pbkdf2(senha, Convert.FromBase64String(p[2]), iter, HashAlgorithmName.SHA256, esperado.Length);
            return CryptographicOperations.FixedTimeEquals(calculado, esperado);
        }
        catch (FormatException) { return false; }
    }

    /// <summary>Hash antigo (menos iterações que o padrão): regerar no próximo login correto.</summary>
    public static bool PrecisaAtualizar(string armazenado) =>
        armazenado.Split('$') is [_, var it, _, _] && int.TryParse(it, out var n) && n < IteracoesPadrao;

    /// <summary>Senha aleatória forte, sem caracteres confundíveis (0/O, 1/l/I).</summary>
    public static string GerarAleatoria(int tamanho = 24) =>
        RandomNumberGenerator.GetString("ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789", tamanho);
}
