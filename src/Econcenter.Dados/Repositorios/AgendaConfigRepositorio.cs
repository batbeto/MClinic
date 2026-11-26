using Econcenter.Core.Dominio;

namespace Econcenter.Dados.Repositorios;

/// <summary>Configurações → Horário de trabalho (econ.horarios_trabalho).</summary>
public static class HorarioRepositorio
{
    public static async Task<List<BlocoGravado>> ListarAsync(BancoEconcenter banco, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con,
            "SELECT id, versao_linha, dia_semana, inicio, fim FROM econ.horarios_trabalho WHERE ativo ORDER BY dia_semana, inicio");
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<BlocoGravado>();
        while (await r.ReadAsync(ct))
            l.Add(new(r.GetInt64(0), r.GetInt32(1),
                      new(r.GetInt16(2), r.GetFieldValue<TimeOnly>(3), r.GetFieldValue<TimeOnly>(4))));
        return l;
    }

    /// <summary>Grava a semana toda numa transação. Se outro computador mudou antes, nada é gravado.</summary>
    public static async Task SalvarAsync(BancoEconcenter banco, IReadOnlyList<DiaTrabalho> semana, IReadOnlyList<BlocoGravado> lidos,
                                         CancellationToken ct = default)
    {
        if (GradeSemanal.Validar(semana) is { } erro) throw new RegraNegocioException(erro);
        var plano = GradeSemanal.Planejar(lidos, semana);
        if (plano.Vazio) return;

        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        foreach (var (atual, novo) in plano.Atualizar)
            if (await Sql.ExecAsync(con, tx,
                    "UPDATE econ.horarios_trabalho SET inicio = @i, fim = @f WHERE id = @id AND versao_linha = @v AND ativo", ct,
                    ("i", novo.Inicio), ("f", novo.Fim), ("id", atual.Id), ("v", atual.VersaoLinha)) == 0)
                throw new ConflitoEdicaoException("horarios_trabalho", atual.Id);
        foreach (var d in plano.Desativar)
            if (await Sql.ExecAsync(con, tx,
                    "UPDATE econ.horarios_trabalho SET ativo = false WHERE id = @id AND versao_linha = @v AND ativo", ct,
                    ("id", d.Id), ("v", d.VersaoLinha)) == 0)
                throw new ConflitoEdicaoException("horarios_trabalho", d.Id);
        foreach (var b in plano.Inserir)
            await Sql.ExecAsync(con, tx,
                "INSERT INTO econ.horarios_trabalho (dia_semana, inicio, fim) VALUES (@d, @i, @f)", ct,
                ("d", (short)b.DiaSemana), ("i", b.Inicio), ("f", b.Fim));
        await tx.CommitAsync(ct);
    }
}

public sealed record ExcecaoAgenda(long Id, DateOnly Data, string Tipo, TimeOnly? Inicio, TimeOnly? Fim,
                                   string? Motivo, bool Ativo, int VersaoLinha);

/// <summary>Configurações → Exceções e urgências (econ.excecoes_agenda).</summary>
public static class ExcecoesRepositorio
{
    public static async Task<List<ExcecaoAgenda>> ListarAsync(BancoEconcenter banco, DateOnly? aPartirDe, bool incluirDesativadas,
                                                              CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT id, data, tipo, inicio, fim, motivo, ativo, versao_linha
              FROM econ.excecoes_agenda
             WHERE (@desde::date IS NULL OR data >= @desde::date) AND (@todas OR ativo)
             ORDER BY data, inicio NULLS FIRST, id
            """, ("desde", aPartirDe), ("todas", incluirDesativadas));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<ExcecaoAgenda>();
        while (await r.ReadAsync(ct))
            l.Add(new(r.GetInt64(0), r.GetFieldValue<DateOnly>(1), r.GetString(2), r.Hora(3), r.Hora(4), r.Texto(5),
                      r.GetBoolean(6), r.GetInt32(7)));
        return l;
    }

    public static async Task<long> InserirAsync(BancoEconcenter banco, DateOnly? data, string tipo, TimeOnly? inicio, TimeOnly? fim,
                                                string? motivo, CancellationToken ct = default)
    {
        if (TiposExcecao.Validar(tipo, data, inicio, fim) is { } erro) throw new RegraNegocioException(erro);
        var fechado = tipo == TiposExcecao.Fechado;
        await using var con = await banco.AbrirAsync(ct);
        return (await Sql.ScalarAsync<long?>(con, null,
            "INSERT INTO econ.excecoes_agenda (data, tipo, inicio, fim, motivo) VALUES (@d, @t, @i, @f, @m) RETURNING id", ct,
            ("d", data!.Value), ("t", tipo), ("i", fechado ? null : inicio), ("f", fechado ? null : fim), ("m", Sql.Nulo(motivo))))!.Value;
    }
}
