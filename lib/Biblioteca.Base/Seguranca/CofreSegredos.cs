using System.Security.Cryptography;
using System.Text;
using Biblioteca.Base.Dominio;

namespace Biblioteca.Base.Seguranca;

/// <summary>
/// Guarda tokens/chaves de integrações cifrados (AES-256-GCM), com a chave derivada (HKDF) de um segredo
/// que todos os computadores do sistema já têm (ex.: a senha do app no banco). Quem só tem uma cópia
/// do banco não lê. Formato: versão (1) | nonce (12) | tag (16) | texto cifrado.
/// Origem: Econcenter (CofreSegredos), com o contexto como parâmetro.
/// </summary>
public sealed class CofreSegredos
{
    private const byte Versao = 1;
    private readonly byte[] _chave;

    /// <param name="segredo">Segredo de origem da chave.</param>
    /// <param name="contexto">Nome único do uso, ex.: "meuapp.integracoes.v1". Contextos diferentes = chaves diferentes.</param>
    public CofreSegredos(string segredo, string contexto)
    {
        _chave = HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(segredo ?? ""), 32,
            Encoding.UTF8.GetBytes(contexto), Encoding.UTF8.GetBytes("cofre"));
    }

    public byte[] Cifrar(string texto)
    {
        var claro = Encoding.UTF8.GetBytes(texto);
        var saida = new byte[29 + claro.Length];
        saida[0] = Versao;
        RandomNumberGenerator.Fill(saida.AsSpan(1, 12));
        using var aes = new AesGcm(_chave, 16);
        aes.Encrypt(saida.AsSpan(1, 12), claro, saida.AsSpan(29), saida.AsSpan(13, 16));
        return saida;
    }

    /// <exception cref="RegraNegocioException">Formato desconhecido ou chave diferente da que cifrou.</exception>
    public string Decifrar(byte[] dados)
    {
        if (dados.Length < 29 || dados[0] != Versao) throw new RegraNegocioException("Chave guardada em formato desconhecido. Digite de novo.");
        var claro = new byte[dados.Length - 29];
        try
        {
            using var aes = new AesGcm(_chave, 16);
            aes.Decrypt(dados.AsSpan(1, 12), dados.AsSpan(29), dados.AsSpan(13, 16), claro);
        }
        catch (CryptographicException)
        {
            throw new RegraNegocioException("Não deu para ler a chave guardada (o segredo mudou?). Digite de novo.");
        }
        return Encoding.UTF8.GetString(claro);
    }
}
