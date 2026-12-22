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

    // ------------------------------------------------------------ senhas de usuários (V017)
    // Formato: pbkdf2-sha256-v$iteracoes$salt_base64$SHA256(chave)_base64, em que chave = PBKDF2(senha, salt, iteracoes).
    // O app deriva a chave (rápido em .NET) e manda só ela para econ.entrar; o banco confere o SHA-256.
    // Quem lê a tabela não consegue entrar (precisaria da chave) e adivinhar a senha custa as mesmas 210 mil voltas.
    private const string AlgoritmoBanco = "pbkdf2-sha256-v";

    public static string GerarParaBanco(string senha)
    {
        ArgumentException.ThrowIfNullOrEmpty(senha);
        var salt = RandomNumberGenerator.GetBytes(TamanhoSalt);
        var chave = Rfc2898DeriveBytes.Pbkdf2(senha, salt, Iteracoes, HashAlgorithmName.SHA256, TamanhoHash);
        return $"{AlgoritmoBanco}${Iteracoes}${Convert.ToBase64String(salt)}${Convert.ToBase64String(SHA256.HashData(chave))}";
    }

    /// <summary>Chave que o app manda para econ.entrar (base64), com o salt e as voltas que econ.login_parametros devolveu.</summary>
    public static string DerivarChave(string senha, int iteracoes, string saltBase64) =>
        Convert.ToBase64String(Rfc2898DeriveBytes.Pbkdf2(senha ?? "", Convert.FromBase64String(saltBase64), iteracoes,
                                                         HashAlgorithmName.SHA256, TamanhoHash));

    /// <summary>V020: a mesma chave em bytes, para calcular a resposta ao desafio do login (<see cref="ProvaDesafio"/>).</summary>
    public static byte[] DerivarChaveBytes(string senha, int iteracoes, string saltBase64) =>
        Rfc2898DeriveBytes.Pbkdf2(senha ?? "", Convert.FromBase64String(saltBase64), iteracoes, HashAlgorithmName.SHA256, TamanhoHash);

    public static bool Conferir(string senha, string? armazenado)
    {
        if (string.IsNullOrEmpty(senha) || string.IsNullOrEmpty(armazenado)) return false;
        var partes = armazenado.Split('$');
        if (partes.Length == 4 && partes[0] == AlgoritmoBanco && int.TryParse(partes[1], out var voltas))
        {
            try
            {
                var chave = Convert.FromBase64String(DerivarChave(senha, voltas, partes[2]));
                return CryptographicOperations.FixedTimeEquals(SHA256.HashData(chave), Convert.FromBase64String(partes[3]));
            }
            catch (FormatException) { return false; }
        }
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
