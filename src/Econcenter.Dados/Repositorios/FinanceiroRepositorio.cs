using Econcenter.Core.Dominio;

namespace Econcenter.Dados.Repositorios;

public sealed record ResumoReceita(long Atendimentos, long Exames, decimal Receita);
public sealed record ReceitaPorExame(string Exame, long Quantidade, decimal Receita);
public sealed record ReceitaPorDia(DateOnly Dia, long Atendimentos, long Exames, decimal Receita);
public sealed record ItemReceita(DateOnly Dia, DateTime DataHora, string AtendimentoCodigo, string PacienteCodigo, string PacienteNome,
                                 string ExameCodigo, string Exame, string FormaPagamento, string? Convenio, decimal Valor);

/// <summary>
/// Financeiro (V004): só receita e quantidade de atendimentos/exames — sem custo, lucro ou margem.
/// Contam os atendimentos presentes, em exame, aguardando laudo e concluídos (cancelado e faltou não contam).
/// O "dia" é o de Caicó/RN (America/Fortaleza).
/// </summary>
public static class FinanceiroRepositorio
{
    /// <summary>Período padrão da tela: o mês atual.</summary>
    public static (DateOnly De, DateOnly Ate) MesAtual(DateOnly hoje) =>
        (new DateOnly(hoje.Year, hoje.Month, 1), new DateOnly(hoje.Year, hoje.Month, DateTime.DaysInMonth(hoje.Year, hoje.Month)));

    private static void Validar(DateOnly de, DateOnly ate)
    {
        if (ate < de) throw new RegraNegocioException("A data \"até\" precisa ser igual ou depois da data \"de\".");
    }

    public static async Task<ResumoReceita> ResumoAsync(BancoEconcenter banco, DateOnly de, DateOnly ate, CancellationToken ct = default)
    {
        Validar(de, ate);
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, "SELECT atendimentos, exames, receita FROM econ.receita_resumo(@de, @ate)", ("de", de), ("ate", ate));
        await using var r = await c.ExecuteReaderAsync(ct);
        await r.ReadAsync(ct);
        return new(r.GetInt64(0), r.GetInt64(1), r.GetDecimal(2));
    }

    public static async Task<List<ReceitaPorExame>> PorExameAsync(BancoEconcenter banco, DateOnly de, DateOnly ate, CancellationToken ct = default)
    {
        Validar(de, ate);
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, "SELECT exame, quantidade, receita FROM econ.receita_por_exame(@de, @ate)", ("de", de), ("ate", ate));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<ReceitaPorExame>();
        while (await r.ReadAsync(ct)) l.Add(new(r.GetString(0), r.GetInt64(1), r.GetDecimal(2)));
        return l;
    }

    public static async Task<List<ReceitaPorDia>> PorDiaAsync(BancoEconcenter banco, DateOnly de, DateOnly ate, CancellationToken ct = default)
    {
        Validar(de, ate);
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con,
            "SELECT dia, atendimentos, exames, receita FROM econ.vw_receita_por_dia WHERE dia BETWEEN @de AND @ate ORDER BY dia",
            ("de", de), ("ate", ate));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<ReceitaPorDia>();
        while (await r.ReadAsync(ct)) l.Add(new(r.GetFieldValue<DateOnly>(0), r.GetInt64(1), r.GetInt64(2), r.GetDecimal(3)));
        return l;
    }

    /// <summary>Relatório detalhado de um dia (cada exame realizado).</summary>
    public static async Task<List<ItemReceita>> ItensDoDiaAsync(BancoEconcenter banco, DateOnly dia, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT dia, data_hora, atendimento_codigo, paciente_codigo, paciente_nome, exame_atendimento_codigo, exame,
                   forma_pagamento, convenio, valor
              FROM econ.vw_receita_itens WHERE dia = @d ORDER BY data_hora, exame_atendimento_codigo
            """, ("d", dia));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<ItemReceita>();
        while (await r.ReadAsync(ct))
            l.Add(new(r.GetFieldValue<DateOnly>(0), r.GetDateTime(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5),
                      r.GetString(6), r.GetString(7), r.Texto(8), r.GetDecimal(9)));
        return l;
    }
}

public sealed record Despesa(long Id, string Codigo, string Descricao, long? CategoriaId, string? Categoria, decimal Valor,
                             DateOnly Competencia, DateOnly? Vencimento, DateOnly? PagoEm, string Situacao, string? FormaPagamento,
                             string? Observacoes, bool Ativo, int VersaoLinha)
{
    public bool Paga => Situacao == DespesasRepositorio.Pago;
}

public sealed class DespesaEdicao
{
    public long? Id { get; set; }
    public int VersaoLinha { get; set; }
    public string Descricao { get; set; } = "";
    public long? CategoriaId { get; set; }
    public string Valor { get; set; } = "";
    public DateOnly Competencia { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public DateOnly? Vencimento { get; set; }
    public bool Paga { get; set; }
    /// <summary>Data do pagamento; vazia ao marcar "pago" = hoje (o banco preenche).</summary>
    public DateOnly? PagoEm { get; set; }
    public string? FormaPagamento { get; set; }
    public string? Observacoes { get; set; }
}

/// <summary>Despesas: situação PAGO / EM ABERTO (o trigger preenche ou limpa pago_em); "excluir" = desativar.</summary>
public static class DespesasRepositorio
{
    public const string Pago = "pago";
    public const string EmAberto = "em_aberto";

    public static async Task<List<(long Id, string Nome)>> CategoriasAsync(BancoEconcenter banco, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, "SELECT id, nome FROM econ.categorias_despesa WHERE ativo ORDER BY nome");
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<(long, string)>();
        while (await r.ReadAsync(ct)) l.Add((r.GetInt64(0), r.GetString(1)));
        return l;
    }

    /// <param name="situacao">null = todas; "pago" ou "em_aberto".</param>
    public static async Task<List<Despesa>> ListarAsync(BancoEconcenter banco, DateOnly de, DateOnly ate, string? situacao, bool incluirExcluidas,
                                                        CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT d.id, d.codigo, d.descricao, d.categoria_id, cat.nome, d.valor, d.data_competencia, d.vencimento, d.pago_em,
                   d.situacao, d.forma_pagamento, d.observacoes, d.ativo, d.versao_linha
              FROM econ.despesas d LEFT JOIN econ.categorias_despesa cat ON cat.id = d.categoria_id
             WHERE d.data_competencia BETWEEN @de AND @ate
               AND (@sit::text IS NULL OR d.situacao = @sit::text)
               AND (@todas OR d.ativo)
             ORDER BY d.ativo DESC, coalesce(d.vencimento, d.data_competencia), d.id
            """, ("de", de), ("ate", ate), ("sit", situacao), ("todas", incluirExcluidas));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<Despesa>();
        while (await r.ReadAsync(ct))
            l.Add(new(r.GetInt64(0), r.GetString(1), r.GetString(2), r.IsDBNull(3) ? null : r.GetInt64(3), r.Texto(4), r.GetDecimal(5),
                      r.GetFieldValue<DateOnly>(6), r.IsDBNull(7) ? null : r.GetFieldValue<DateOnly>(7),
                      r.IsDBNull(8) ? null : r.GetFieldValue<DateOnly>(8), r.GetString(9), r.Texto(10), r.Texto(11), r.GetBoolean(12), r.GetInt32(13)));
        return l;
    }

    /// <summary>Nova ou edição (com trava otimista). Retorna o id.</summary>
    public static async Task<long> SalvarAsync(BancoEconcenter banco, DespesaEdicao d, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(d.Descricao)) throw new RegraNegocioException("Escreva a descrição da despesa.");
        if (!Dinheiro.TentarLer(d.Valor, out var valor) || valor <= 0) throw new RegraNegocioException("Confira o valor (ex.: 350,00).");
        (string, object?)[] p =
        [
            ("desc", d.Descricao.Trim()), ("cat", d.CategoriaId), ("val", valor), ("comp", d.Competencia), ("venc", d.Vencimento),
            ("sit", d.Paga ? Pago : EmAberto), ("pago", d.Paga ? d.PagoEm : null), ("forma", Sql.Nulo(d.FormaPagamento)),
            ("obs", Sql.Nulo(d.Observacoes)),
        ];
        await using var con = await banco.AbrirAsync(ct);
        if (d.Id is null)
            return (await Sql.ScalarAsync<long?>(con, null, """
                INSERT INTO econ.despesas (descricao, categoria_id, valor, data_competencia, vencimento, situacao, pago_em, forma_pagamento, observacoes)
                VALUES (@desc, @cat, @val, @comp, @venc, @sit, @pago, @forma, @obs) RETURNING id
                """, ct, p))!.Value;
        if (await Sql.ExecAsync(con, null, """
                UPDATE econ.despesas SET descricao = @desc, categoria_id = @cat, valor = @val, data_competencia = @comp, vencimento = @venc,
                       situacao = @sit, pago_em = @pago, forma_pagamento = @forma, observacoes = @obs
                 WHERE id = @id AND versao_linha = @v
                """, ct, [.. p, ("id", d.Id.Value), ("v", d.VersaoLinha)]) == 0)
            throw new ConflitoEdicaoException("despesas", d.Id.Value);
        return d.Id.Value;
    }

    /// <summary>"Excluir" (ativo = false) ou restaurar.</summary>
    public static Task<int> AlternarAsync(BancoEconcenter banco, long id, int versao, bool ativo, CancellationToken ct = default) =>
        Linhas.AlternarAtivoAsync(banco, "despesas", id, versao, ativo, ct);
}
