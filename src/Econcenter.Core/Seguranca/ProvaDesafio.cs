using System.Security.Cryptography;
using System.Text;

namespace Econcenter.Core.Seguranca;

/// <summary>
/// V020 — prova de posse de um segredo de 32 bytes sem mandar o segredo (no estilo do SCRAM).
/// O banco guarda só o verificador = SHA256(segredo). Para cada desafio de uso único:
///   prova = segredo xor HMAC-SHA256(verificador, finalidade + desafio)
/// O banco recupera o segredo com o verificador e confere SHA256(segredo) = verificador (econ.prova_confere).
/// Quem captura a prova não a reaproveita (o desafio muda e vale uma vez) e não tira o segredo dela sem o verificador.
/// Usado para a senha (segredo = chave PBKDF2) e para o computador (segredo guardado com DPAPI).
/// </summary>
public static class ProvaDesafio
{
    public const string Login = "econ-login|";
    public const string Dispositivo = "econ-disp|";
    public const string Troca = "econ-troca|";
    public const int Tamanho = 32;

    public static byte[] NovoSegredo() => RandomNumberGenerator.GetBytes(Tamanho);

    public static byte[] Verificador(byte[] segredo) => SHA256.HashData(segredo);

    public static byte[] Calcular(byte[] segredo, string finalidade, byte[] desafio)
    {
        if (segredo.Length != Tamanho) throw new ArgumentException("O segredo tem de ter 32 bytes.", nameof(segredo));
        var mac = HMACSHA256.HashData(Verificador(segredo), Mensagem(finalidade, desafio));
        var prova = new byte[Tamanho];
        for (var i = 0; i < Tamanho; i++) prova[i] = (byte)(segredo[i] ^ mac[i]);
        return prova;
    }

    private static byte[] Mensagem(string finalidade, byte[] desafio) => [.. Encoding.UTF8.GetBytes(finalidade), .. desafio];

    /// <summary>A mesma conferência do banco (para testes de regra).</summary>
    public static bool Confere(byte[] verificador, string finalidade, byte[] desafio, byte[] prova)
    {
        if (verificador.Length != Tamanho || prova.Length != Tamanho) return false;
        var mac = HMACSHA256.HashData(verificador, Mensagem(finalidade, desafio));
        var segredo = new byte[Tamanho];
        for (var i = 0; i < Tamanho; i++) segredo[i] = (byte)(prova[i] ^ mac[i]);
        return CryptographicOperations.FixedTimeEquals(SHA256.HashData(segredo), verificador);
    }
}
