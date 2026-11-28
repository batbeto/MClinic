using System.Security.Cryptography;
using System.Text;
using Econcenter.Core.Dominio;

namespace Econcenter.Dados.Seguranca;

/// <summary>
/// Guarda tokens e chaves das integrações (WhatsApp, nuvem, Drive) cifrados no banco (integracoes.segredo_cifrado),
/// com AES-256-GCM. A chave sai da senha do usuário do app no banco (econcenter_app), que todo computador da clínica
/// já tem no config.ini: assim qualquer estação lê o token, e quem só tem uma cópia do banco não lê.
/// Se a senha do app mudar, os tokens precisam ser digitados de novo (a tela avisa).
/// Formato: versão (1 byte) | nonce (12) | tag (16) | texto cifrado.
/// </summary>
public sealed class CofreSegredos
{
    private const byte Versao = 1;
    private readonly byte[] _chave;

    public CofreSegredos(string senhaApp)
    {
        _chave = HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(senhaApp ?? ""), 32,
            Encoding.UTF8.GetBytes("econcenter.segredos.v1"), Encoding.UTF8.GetBytes("integracoes"));
    }

    public byte[] Cifrar(string texto)
    {
        var claro = Encoding.UTF8.GetBytes(texto);
        var saida = new byte[1 + 12 + 16 + claro.Length];
        saida[0] = Versao;
        var nonce = saida.AsSpan(1, 12);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(_chave, 16);
        aes.Encrypt(nonce, claro, saida.AsSpan(29), saida.AsSpan(13, 16));
        return saida;
    }

    public string Decifrar(byte[] dados)
    {
        if (dados.Length < 29 || dados[0] != Versao) throw new RegraNegocioException("Chave guardada em formato desconhecido. Digite de novo em Integrações.");
        var claro = new byte[dados.Length - 29];
        try
        {
            using var aes = new AesGcm(_chave, 16);
            aes.Decrypt(dados.AsSpan(1, 12), dados.AsSpan(29), dados.AsSpan(13, 16), claro);
        }
        catch (CryptographicException)
        {
            throw new RegraNegocioException("Não deu para ler as chaves guardadas (a senha do banco mudou?). Digite de novo em Integrações.");
        }
        return Encoding.UTF8.GetString(claro);
    }
}
