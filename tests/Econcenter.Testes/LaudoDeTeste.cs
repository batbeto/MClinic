using Econcenter.Dados;
using Npgsql;

namespace Econcenter.Testes;

/// <summary>
/// Laudo novo (rascunho) no banco de teste, para os testes da Marina: Fígado com 3 linhas e Baço com 2,
/// conclusão "Exame normal.". Cada chamada cria um paciente e um atendimento novos (nada se apaga).
/// </summary>
internal static class LaudoDeTeste
{
    public sealed record Criado(long Laudo, long Figado, long Baco, long[] LinhasFigado, long[] LinhasBaco);

    public static async Task<object?> ExecutarAsync(BancoEconcenter b, string sql, params (string, object?)[] p)
    {
        await using var con = await b.AbrirAsync();
        await using var c = new NpgsqlCommand(sql, con);
        foreach (var (n, v) in p) c.Parameters.AddWithValue(n, v ?? DBNull.Value);
        var r = await c.ExecuteScalarAsync();
        return r is DBNull ? null : r;
    }

    public static async Task<long> LongoAsync(BancoEconcenter b, string sql, params (string, object?)[] p) => Convert.ToInt64(await ExecutarAsync(b, sql, p));

    public static async Task<Criado> NovoAsync(BancoEconcenter b)
    {
        var paciente = await LongoAsync(b, "INSERT INTO econ.pacientes (nome) VALUES (@n) RETURNING id", ("n", "Marina teste " + Guid.NewGuid().ToString("N")[..8]));
        var atend = await LongoAsync(b, "INSERT INTO econ.atendimentos (paciente_id, data_hora) VALUES (@p, now()) RETURNING id", ("p", paciente));
        var item = await LongoAsync(b, """
            INSERT INTO econ.atendimento_exames (atendimento_id, numero, exame_id) VALUES (@a, 1, (SELECT min(id) FROM econ.exames WHERE ativo)) RETURNING id
            """, ("a", atend));
        var laudo = await LongoAsync(b, "INSERT INTO econ.laudos (atendimento_exame_id, impressao_diagnostica) VALUES (@i, 'Exame normal.') RETURNING id", ("i", item));
        var figado = await LongoAsync(b, "INSERT INTO econ.laudo_estruturas (laudo_id, nome, ordem) VALUES (@l, 'Fígado', 1) RETURNING id", ("l", laudo));
        var baco = await LongoAsync(b, "INSERT INTO econ.laudo_estruturas (laudo_id, nome, ordem) VALUES (@l, 'Baço', 2) RETURNING id", ("l", laudo));
        async Task<long[]> Linhas(long est, string[] textos)
        {
            var ids = new long[textos.Length];
            for (var i = 0; i < textos.Length; i++)
                ids[i] = await LongoAsync(b, """
                    INSERT INTO econ.laudo_linhas (laudo_id, laudo_estrutura_id, texto_modelo, texto_final, ordem) VALUES (@l, @e, @t, @t, @o) RETURNING id
                    """, ("l", laudo), ("e", est), ("t", textos[i]), ("o", i + 1));
            return ids;
        }
        var lf = await Linhas(figado, ["Fígado de forma e tamanho normais.", "Ecotextura homogênea.", "Sem lesões focais."]);
        var lb = await Linhas(baco, ["Baço de tamanho normal.", "Ecotextura preservada."]);
        return new Criado(laudo, figado, baco, lf, lb);
    }
}
