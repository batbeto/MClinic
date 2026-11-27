using Econcenter.Core.Dominio;

namespace Econcenter.Dados.Repositorios;

public sealed record ResumoReceita(long Atendimentos, long Exames, decimal Receita);
public sealed record ReceitaPorExame(string Exame, long Quantidade, decimal Receita);
public sealed record ReceitaPorDia(DateOnly Dia, long Atendimentos, long Exames, decimal Receita);
public sealed record ItemReceita(DateOnly Dia, DateTime DataHora, string AtendimentoCodigo, string PacienteCodigo, string PacienteNome,
                                 string ExameCodigo, string Exame, string FormaPagamento, string? Convenio, decimal Valor);
/// <summary>Uma linha do relatório detalhado: um atendimento realizado.</summary>
public sealed record LinhaRelatorio(DateOnly Dia, DateTime DataHora, string AtendimentoCodigo, string PacienteNome, string Exames,
                                    string Pagamento, decimal Valor, int QtdExames);
public sealed record RecebidoForma(string Forma, long Atendimentos, decimal Total);
public sealed record AReceberConvenio(string Convenio, long Exames, decimal Total);
/// <summary>Atendimento particular finalizado com pagamento diferente do valor dos exames.</summary>
public sealed record DiferencaPagamento(DateOnly Dia, string AtendimentoCodigo, string PacienteNome, decimal Valor, decimal Pago)
{
    public decimal Diferenca => Valor - Pago;
}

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

    /// <summary>
    /// Relatório detalhado: cada atendimento realizado (Finalizou) no período, com os exames feitos,
    /// a forma de pagamento (convênio, as formas registradas no particular, ou "Particular"/"Cortesia") e o valor.
    /// </summary>
    public static async Task<List<LinhaRelatorio>> RelatorioAsync(BancoEconcenter banco, DateOnly de, DateOnly ate, CancellationToken ct = default)
    {
        Validar(de, ate);
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT i.dia, min(i.data_hora), i.atendimento_codigo, i.paciente_nome,
                   string_agg(i.exame, ' + ' ORDER BY i.exame_atendimento_codigo),
                   coalesce(min(i.convenio),
                            (SELECT string_agg(DISTINCT f.nome, ' + ')
                               FROM econ.atendimento_pagamentos pg JOIN econ.formas_pagamento f ON f.id = pg.forma_pagamento_id
                              WHERE pg.atendimento_id = i.atendimento_id AND pg.ativo),
                            CASE min(i.forma_pagamento) WHEN 'cortesia' THEN 'Cortesia' ELSE 'Particular' END),
                   sum(i.valor), count(*)
              FROM econ.vw_receita_itens i
             WHERE i.dia BETWEEN @de AND @ate
             GROUP BY i.dia, i.atendimento_id, i.atendimento_codigo, i.paciente_nome
             ORDER BY i.dia DESC, min(i.data_hora), i.atendimento_codigo
            """, ("de", de), ("ate", ate));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<LinhaRelatorio>();
        while (await r.ReadAsync(ct))
            l.Add(new(r.GetFieldValue<DateOnly>(0), r.GetDateTime(1).ToLocalTime(), r.GetString(2), r.GetString(3), r.GetString(4),
                      r.GetString(5), r.GetDecimal(6), (int)r.GetInt64(7)));
        return l;
    }

    /// <summary>Caixa de um dia: o que entrou por forma de pagamento (econ.recebido_por_forma, só Finalizou).</summary>
    public static async Task<List<RecebidoForma>> CaixaAsync(BancoEconcenter banco, DateOnly dia, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, "SELECT forma_pagamento, atendimentos, total FROM econ.recebido_por_forma(@d, @d)", ("d", dia));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<RecebidoForma>();
        while (await r.ReadAsync(ct)) l.Add(new(r.GetString(0), r.GetInt64(1), r.GetDecimal(2)));
        return l;
    }

    /// <summary>
    /// Conferência receita × recebido: atendimentos particulares finalizados no período cujo pagamento registrado
    /// é diferente do valor dos exames (desconto, troco errado ou pagamento ainda não registrado).
    /// </summary>
    public static async Task<List<DiferencaPagamento>> DiferencasAsync(BancoEconcenter banco, DateOnly de, DateOnly ate, CancellationToken ct = default)
    {
        Validar(de, ate);
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT x.dia, x.codigo, x.nome, x.valor, x.pago
              FROM (SELECT (a.data_hora AT TIME ZONE 'America/Fortaleza')::date AS dia, a.data_hora, a.codigo, p.nome,
                           coalesce((SELECT sum(ae.valor) FROM econ.atendimento_exames ae WHERE ae.atendimento_id = a.id AND ae.ativo), 0) AS valor,
                           coalesce((SELECT sum(pg.valor) FROM econ.atendimento_pagamentos pg WHERE pg.atendimento_id = a.id AND pg.ativo), 0) AS pago
                      FROM econ.atendimentos a JOIN econ.pacientes p ON p.id = a.paciente_id
                     WHERE a.ativo AND a.status = 'finalizado' AND a.forma_pagamento = 'particular') x
             WHERE x.dia BETWEEN @de AND @ate AND x.valor <> x.pago
             ORDER BY x.data_hora
            """, ("de", de), ("ate", ate));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<DiferencaPagamento>();
        while (await r.ReadAsync(ct)) l.Add(new(r.GetFieldValue<DateOnly>(0), r.GetString(1), r.GetString(2), r.GetDecimal(3), r.GetDecimal(4)));
        return l;
    }

    /// <summary>Exames de convênio realizados no período (o que a clínica tem a receber; a cobrança por guia é da Fase 5).</summary>
    public static async Task<List<AReceberConvenio>> ConveniosAsync(BancoEconcenter banco, DateOnly de, DateOnly ate, CancellationToken ct = default)
    {
        Validar(de, ate);
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT convenio, count(*), sum(valor) FROM econ.vw_receita_itens
             WHERE convenio IS NOT NULL AND dia BETWEEN @de AND @ate
             GROUP BY convenio ORDER BY sum(valor) DESC
            """, ("de", de), ("ate", ate));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<AReceberConvenio>();
        while (await r.ReadAsync(ct)) l.Add(new(r.GetString(0), r.GetInt64(1), r.GetDecimal(2)));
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
    /// <param name="porVencimento">true = filtra pelo vencimento (sem vencimento: pela competência), como na tela; false = pela competência.</param>
    public static async Task<List<Despesa>> ListarAsync(BancoEconcenter banco, DateOnly de, DateOnly ate, string? situacao, bool incluirExcluidas,
                                                        CancellationToken ct = default, bool porVencimento = false)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT d.id, d.codigo, d.descricao, d.categoria_id, cat.nome, d.valor, d.data_competencia, d.vencimento, d.pago_em,
                   d.situacao, d.forma_pagamento, d.observacoes, d.ativo, d.versao_linha
              FROM econ.despesas d LEFT JOIN econ.categorias_despesa cat ON cat.id = d.categoria_id
             WHERE (CASE WHEN @pv THEN coalesce(d.vencimento, d.data_competencia) ELSE d.data_competencia END) BETWEEN @de AND @ate
               AND (@sit::text IS NULL OR d.situacao = @sit::text)
               AND (@todas OR d.ativo)
             ORDER BY coalesce(d.vencimento, d.data_competencia), d.id
            """, ("de", de), ("ate", ate), ("sit", situacao), ("todas", incluirExcluidas), ("pv", porVencimento));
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

    /// <summary>Formulário preenchido com uma despesa da lista (Editar).</summary>
    public static DespesaEdicao ParaEdicao(Despesa d) => new()
    {
        Id = d.Id, VersaoLinha = d.VersaoLinha, Descricao = d.Descricao, CategoriaId = d.CategoriaId, Valor = Dinheiro.Formatar(d.Valor),
        Competencia = d.Competencia, Vencimento = d.Vencimento, Paga = d.Paga, PagoEm = d.PagoEm, FormaPagamento = d.FormaPagamento,
        Observacoes = d.Observacoes,
    };

    /// <summary>Clique no selo: PAGO ⇄ EM ABERTO (com trava otimista).</summary>
    public static Task<long> TrocarSituacaoAsync(BancoEconcenter banco, Despesa d, CancellationToken ct = default)
    {
        var e = ParaEdicao(d);
        e.Paga = !d.Paga;
        e.PagoEm = null;
        return SalvarAsync(banco, e, ct);
    }

    /// <summary>"Excluir" (ativo = false) ou restaurar.</summary>
    public static Task<int> AlternarAsync(BancoEconcenter banco, long id, int versao, bool ativo, CancellationToken ct = default) =>
        Linhas.AlternarAtivoAsync(banco, "despesas", id, versao, ativo, ct);
}
