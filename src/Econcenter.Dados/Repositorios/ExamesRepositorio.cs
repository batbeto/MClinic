using Econcenter.Core.Dominio;

namespace Econcenter.Dados.Repositorios;

public sealed record ExameLista(long Id, string Codigo, string Nome, string? CodigoTuss, int DuracaoMin, decimal Preco, decimal Custo,
                                string? Preparo, bool Avulso, bool Ativo, int VersaoLinha, int Estruturas);

public sealed record EstruturaExame
{
    public long? Id { get; init; }
    public string Nome { get; init; } = "";
    public string TextoNormal { get; init; } = "";
    public bool Ativo { get; init; } = true;
    public int VersaoLinha { get; init; }
}

public sealed record Exame
{
    public long? Id { get; init; }
    public string Codigo { get; init; } = "";
    public string Nome { get; init; } = "";
    public string? CodigoTuss { get; init; }
    public int DuracaoMin { get; init; } = 20;
    public decimal Preco { get; init; }
    public decimal Custo { get; init; }
    public string? Preparo { get; init; }
    public string? ConclusaoNormal { get; init; }
    public bool Avulso { get; init; }
    public bool Ativo { get; init; } = true;
    public int VersaoLinha { get; init; }
    public IReadOnlyList<EstruturaExame> Estruturas { get; init; } = [];

    public string? Validar()
    {
        if (string.IsNullOrWhiteSpace(Nome)) return "Preencha pelo menos o nome e o preço.";
        if (DuracaoMin is < 5 or > 240) return "A duração vai de 5 a 240 minutos (é só uma estimativa).";
        if (Estruturas.Any(e => string.IsNullOrWhiteSpace(e.Nome) && !string.IsNullOrWhiteSpace(e.TextoNormal)))
            return "Dê um nome a cada estrutura do laudo normal.";
        return null;
    }
}

/// <summary>Cadastro de exames, preparo e estruturas com texto Normal.</summary>
public static class ExamesRepositorio
{
    public static async Task<List<ExameLista>> ListarAsync(BancoEconcenter banco, bool incluirDesativados, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT x.id, x.codigo, x.nome, x.codigo_tuss, x.duracao_estimada_min, x.preco_particular, x.custo_estimado,
                   x.preparo, x.avulso, x.ativo, x.versao_linha,
                   (SELECT count(*) FROM econ.exame_estruturas s WHERE s.exame_id = x.id AND s.ativo)::int
              FROM econ.exames x
             WHERE @todos OR x.ativo
             ORDER BY x.ativo DESC, x.id
            """, ("todos", incluirDesativados));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<ExameLista>();
        while (await r.ReadAsync(ct))
            l.Add(new(r.GetInt64(0), r.GetString(1), r.GetString(2), r.Texto(3), r.GetInt16(4), r.GetDecimal(5), r.GetDecimal(6),
                      r.Texto(7), r.GetBoolean(8), r.GetBoolean(9), r.GetInt32(10), r.GetInt32(11)));
        return l;
    }

    public static async Task<Exame?> ObterAsync(BancoEconcenter banco, long id, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        Exame? e = null;
        await using (var c = Sql.Cmd(con, """
            SELECT id, codigo, nome, codigo_tuss, duracao_estimada_min, preco_particular, custo_estimado, preparo,
                   conclusao_normal, avulso, ativo, versao_linha
              FROM econ.exames WHERE id = @id
            """, ("id", id)))
        await using (var r = await c.ExecuteReaderAsync(ct))
            if (await r.ReadAsync(ct))
                e = new Exame
                {
                    Id = r.GetInt64(0), Codigo = r.GetString(1), Nome = r.GetString(2), CodigoTuss = r.Texto(3), DuracaoMin = r.GetInt16(4),
                    Preco = r.GetDecimal(5), Custo = r.GetDecimal(6), Preparo = r.Texto(7), ConclusaoNormal = r.Texto(8),
                    Avulso = r.GetBoolean(9), Ativo = r.GetBoolean(10), VersaoLinha = r.GetInt32(11),
                };
        if (e is null) return null;

        var estruturas = new List<EstruturaExame>();
        await using (var c = Sql.Cmd(con, """
            SELECT id, nome, texto_normal, ativo, versao_linha FROM econ.exame_estruturas
             WHERE exame_id = @id ORDER BY ordem, id
            """, ("id", id)))
        await using (var r = await c.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
                estruturas.Add(new() { Id = r.GetInt64(0), Nome = r.GetString(1), TextoNormal = r.GetString(2), Ativo = r.GetBoolean(3), VersaoLinha = r.GetInt32(4) });
        return e with { Estruturas = estruturas };
    }

    /// <summary>
    /// Novo ou edição, junto com as estruturas, numa transação. Ao salvar um exame "adicionado no balcão",
    /// ele deixa de ser avulso. Retorna o id.
    /// </summary>
    public static async Task<long> SalvarAsync(BancoEconcenter banco, Exame e, CancellationToken ct = default)
    {
        if (e.Validar() is { } erro) throw new RegraNegocioException(erro);
        await using var con = await banco.AbrirAsync(ct);

        if (await Sql.ScalarAsync<long>(con, null,
                "SELECT count(*) FROM econ.exames WHERE ativo AND econ.sem_acento(nome) = econ.sem_acento(@n) AND (@id::bigint IS NULL OR id <> @id::bigint)",
                ct, ("n", e.Nome.Trim()), ("id", e.Id)) > 0)
            throw new RegraNegocioException("Já existe um exame ativo com esse nome.");

        await using var tx = await con.BeginTransactionAsync(ct);
        (string, object?)[] campos =
        [
            ("n", e.Nome.Trim()), ("tuss", Sql.Nulo(e.CodigoTuss)), ("dur", (short)e.DuracaoMin), ("preco", e.Preco), ("custo", e.Custo),
            ("prep", Sql.Nulo(e.Preparo)), ("concl", Sql.Nulo(e.ConclusaoNormal)),
        ];
        long id;
        if (e.Id is null)
        {
            id = (await Sql.ScalarAsync<long?>(con, tx, """
                INSERT INTO econ.exames (nome, codigo_tuss, duracao_estimada_min, preco_particular, custo_estimado, preparo, conclusao_normal)
                VALUES (@n, @tuss, @dur, @preco, @custo, @prep, @concl) RETURNING id
                """, ct, campos))!.Value;
        }
        else
        {
            id = e.Id.Value;
            var ok = await Sql.ExecAsync(con, tx, """
                UPDATE econ.exames SET nome = @n, codigo_tuss = @tuss, duracao_estimada_min = @dur, preco_particular = @preco,
                       custo_estimado = @custo, preparo = @prep, conclusao_normal = @concl, avulso = false
                 WHERE id = @id AND versao_linha = @v
                """, ct, [.. campos, ("id", id), ("v", e.VersaoLinha)]);
            if (ok == 0) throw new ConflitoEdicaoException("exames", id);
        }

        short ordem = 0;
        foreach (var s in e.Estruturas)
        {
            if (s.Id is null && string.IsNullOrWhiteSpace(s.Nome)) continue;   // linha nova deixada em branco
            ordem++;
            if (s.Id is null)
                await Sql.ExecAsync(con, tx, """
                    INSERT INTO econ.exame_estruturas (exame_id, nome, texto_normal, ordem, ativo) VALUES (@e, @n, @t, @o, @a)
                    """, ct, ("e", id), ("n", s.Nome.Trim()), ("t", s.TextoNormal.Trim()), ("o", ordem), ("a", s.Ativo));
            else if (await Sql.ExecAsync(con, tx, """
                    UPDATE econ.exame_estruturas SET nome = @n, texto_normal = @t, ordem = @o, ativo = @a
                     WHERE id = @id AND exame_id = @e AND versao_linha = @v
                    """, ct, ("n", string.IsNullOrWhiteSpace(s.Nome) ? "(sem nome)" : s.Nome.Trim()), ("t", s.TextoNormal.Trim()),
                    ("o", ordem), ("a", s.Ativo), ("id", s.Id.Value), ("e", id), ("v", s.VersaoLinha)) == 0)
                throw new ConflitoEdicaoException("exame_estruturas", s.Id.Value);
        }
        await tx.CommitAsync(ct);
        return id;
    }
}
