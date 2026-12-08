using Econcenter.Core.Dominio;
using Econcenter.Dados;
using Npgsql;

namespace Econcenter.Desktop.Servicos;

/// <summary>
/// Página "Marina (teste)" (Parte 03): cria um laudo de teste no banco de desenvolvimento — paciente "Marina teste …",
/// Fígado com 3 linhas e Baço com 2 (o mesmo do LaudoDeTeste dos testes automáticos). Só no build de desenvolvimento;
/// nada é apagado depois. No build da clínica (Release) recusa.
/// </summary>
public static class MarinaTesteFumaca
{
    public sealed record Laudo(long Id, string Codigo);

    public static async Task<Laudo> NovoLaudoAsync(BancoEconcenter banco, CancellationToken ct = default)
    {
#if DEBUG
        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        async Task<long> Id(string sql, params (string, object)[] ps)
        {
            await using var c = new NpgsqlCommand(sql, con, tx);
            foreach (var (n, v) in ps) c.Parameters.AddWithValue(n, v);
            return Convert.ToInt64(await c.ExecuteScalarAsync(ct));
        }
        var paciente = await Id("INSERT INTO econ.pacientes (nome) VALUES (@n) RETURNING id", ("n", "Marina teste " + DateTime.Now.ToString("dd/MM HH:mm:ss")));
        var atend = await Id("INSERT INTO econ.atendimentos (paciente_id, data_hora) VALUES (@p, now()) RETURNING id", ("p", paciente));
        var item = await Id("""
            INSERT INTO econ.atendimento_exames (atendimento_id, numero, exame_id)
            VALUES (@a, 1, (SELECT min(id) FROM econ.exames WHERE ativo)) RETURNING id
            """, ("a", atend));
        var laudo = await Id("INSERT INTO econ.laudos (atendimento_exame_id, impressao_diagnostica) VALUES (@i, 'Exame normal.') RETURNING id", ("i", item));
        foreach (var (nome, ordem, linhas) in new[]
        {
            ("Fígado", 1, new[] { "Fígado de forma e tamanho normais.", "Ecotextura homogênea.", "Sem lesões focais." }),
            ("Baço", 2, new[] { "Baço de tamanho normal.", "Ecotextura preservada." }),
        })
        {
            var est = await Id("INSERT INTO econ.laudo_estruturas (laudo_id, nome, ordem) VALUES (@l, @n, @o) RETURNING id", ("l", laudo), ("n", nome), ("o", ordem));
            for (var i = 0; i < linhas.Length; i++)
                await Id("""
                    INSERT INTO econ.laudo_linhas (laudo_id, laudo_estrutura_id, texto_modelo, texto_final, ordem) VALUES (@l, @e, @t, @t, @o) RETURNING id
                    """, ("l", laudo), ("e", est), ("t", linhas[i]), ("o", i + 1));
        }
        await using var cod = new NpgsqlCommand("SELECT codigo FROM econ.laudos WHERE id = @id", con, tx);
        cod.Parameters.AddWithValue("id", laudo);
        var codigo = (string)(await cod.ExecuteScalarAsync(ct))!;
        await tx.CommitAsync(ct);
        return new Laudo(laudo, codigo);
#else
        await Task.CompletedTask;
        throw new RegraNegocioException("O teste da Marina só roda no build de desenvolvimento.");
#endif
    }
}
