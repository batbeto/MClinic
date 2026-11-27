using System.Security.Cryptography;
using System.Text;

namespace Econcenter.Dados.Repositorios;

public sealed record LinkResultado(long Id, string Url, string Codigo, DateTime ExpiraEm, int Acessos, string? Titulo);

/// <summary>
/// Link do paciente (resultado na nuvem com validade). No banco fica só o hash do token (o que a nuvem confere)
/// e o endereço cifrado, para a mensagem "Resultado pronto" poder mandá-lo.
/// </summary>
public static class LinksRepositorio
{
    /// <summary>Token novo: 32 bytes aleatórios em base64url (impossível de adivinhar).</summary>
    public static string NovoToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Código de acesso de 6 números que vai na mensagem junto com o link (protótipo Portal).</summary>
    public static string NovoCodigo() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("000000");

    public static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    public static async Task<long> CriarAsync(BancoEconcenter banco, long atendimentoId, string token, string url, string codigo, DateTime expira, string titulo, int arquivos,
                                              CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        // Um link valendo por atendimento: o novo substitui o anterior
        await Sql.ExecAsync(con, tx, "UPDATE econ.links_paciente SET ativo = false WHERE atendimento_id = @a AND ativo", ct, ("a", atendimentoId));
        var id = (await Sql.ScalarAsync<long?>(con, tx, """
            INSERT INTO econ.links_paciente (atendimento_id, token_hash, expira_em, url_cifrada, titulo, arquivos)
            VALUES (@a, @h, @e, @u, @t, @n) RETURNING id
            """, ct, ("a", atendimentoId), ("h", Hash(token)), ("e", expira.ToUniversalTime()), ("u", banco.Cofre.Cifrar(url + "\n" + codigo)), ("t", titulo), ("n", arquivos)))!.Value;
        await tx.CommitAsync(ct);
        return id;
    }

    public static async Task<LinkResultado?> UltimoAsync(BancoEconcenter banco, long atendimentoId, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT id, url_cifrada, expira_em, acessos, titulo FROM econ.links_paciente
             WHERE atendimento_id = @a AND ativo AND expira_em > now() AND url_cifrada IS NOT NULL
             ORDER BY id DESC LIMIT 1
            """, ("a", atendimentoId));
        await using var r = await c.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        var partes = banco.Cofre.Decifrar(r.GetFieldValue<byte[]>(1)).Split('\n');
        return new(r.GetInt64(0), partes[0], partes.Length > 1 ? partes[1] : "", r.GetDateTime(2).ToLocalTime(), r.GetInt32(3), r.Texto(4));
    }

    /// <summary>Tira do ar (ativo = false). A nuvem é avisada pela tela.</summary>
    public static async Task RevogarAsync(BancoEconcenter banco, long id, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await Sql.ExecAsync(con, null, "UPDATE econ.links_paciente SET ativo = false WHERE id = @id", ct, ("id", id));
    }
}
