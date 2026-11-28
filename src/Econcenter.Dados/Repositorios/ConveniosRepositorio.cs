using Econcenter.Core.Dominio;
using Npgsql;

namespace Econcenter.Dados.Repositorios;

public sealed record ConvenioLista(long Id, string Codigo, string Nome, string? RegistroAns, string? CodigoPrestador, string? VersaoTiss,
                                   bool ExigeSenha, int? PrazoDias, string FormaEnvio, string? Contato, string? Observacoes,
                                   bool Ativo, int VersaoLinha, int GuiasAbertas);

public sealed class ConvenioEdicao
{
    public long? Id { get; set; }
    public int VersaoLinha { get; set; }
    public string Nome { get; set; } = "";
    public string? RegistroAns { get; set; }
    public string? CodigoPrestador { get; set; }
    public string? VersaoTiss { get; set; } = "4.01.00";
    public bool ExigeSenha { get; set; } = true;
    public string Prazo { get; set; } = "30";
    public string FormaEnvio { get; set; } = "xml_portal";
    public string? Contato { get; set; }
    public string? Observacoes { get; set; }
}

/// <summary>Uma linha da "Tabela de preços deste convênio" (todo exame ativo aparece; sem preço = usa o particular).</summary>
public sealed record PrecoConvenio(long ExameId, string Exame, string? TussExame, decimal PrecoParticular, long? PrecoId, string? Tuss, decimal? Valor)
{
    public string TussUsado => Tuss ?? TussExame ?? "";
}

/// <summary>Convênios: cadastro, tabela de preços e o seletor da Agenda.</summary>
public static class ConveniosRepositorio
{
    /// <summary>Convênios ativos para o seletor de pagamento da Agenda.</summary>
    public static async Task<List<(long Id, string Nome, bool ExigeSenha)>> AtivosAsync(BancoEconcenter banco, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, "SELECT id, nome, exige_senha FROM econ.convenios WHERE ativo ORDER BY nome");
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<(long, string, bool)>();
        while (await r.ReadAsync(ct)) l.Add((r.GetInt64(0), r.GetString(1), r.GetBoolean(2)));
        return l;
    }

    public static async Task<List<ConvenioLista>> ListarAsync(BancoEconcenter banco, bool incluirDesativados, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT c.id, c.codigo, c.nome, c.registro_ans, c.codigo_prestador, c.versao_tiss, c.exige_senha, c.prazo_pagamento_dias,
                   c.forma_envio, c.contato, c.observacoes, c.ativo, c.versao_linha,
                   (SELECT count(*) FROM econ.guias g WHERE g.convenio_id = c.id AND g.ativo
                       AND g.status IN ('pendente', 'autorizada', 'realizada'))::int
              FROM econ.convenios c
             WHERE @todos OR c.ativo
             ORDER BY c.ativo DESC, c.nome
            """, ("todos", incluirDesativados));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<ConvenioLista>();
        while (await r.ReadAsync(ct))
            l.Add(new(r.GetInt64(0), r.GetString(1), r.GetString(2), r.Texto(3), r.Texto(4), r.Texto(5), r.GetBoolean(6),
                      r.IsDBNull(7) ? null : r.GetInt32(7), r.GetString(8), r.Texto(9), r.Texto(10), r.GetBoolean(11), r.GetInt32(12), r.GetInt32(13)));
        return l;
    }

    public static ConvenioEdicao ParaEdicao(ConvenioLista c) => new()
    {
        Id = c.Id, VersaoLinha = c.VersaoLinha, Nome = c.Nome, RegistroAns = c.RegistroAns, CodigoPrestador = c.CodigoPrestador,
        VersaoTiss = c.VersaoTiss, ExigeSenha = c.ExigeSenha, Prazo = c.PrazoDias?.ToString() ?? "", FormaEnvio = c.FormaEnvio,
        Contato = c.Contato, Observacoes = c.Observacoes,
    };

    /// <summary>Novo ou edição (trava otimista). Retorna o id.</summary>
    public static async Task<long> SalvarAsync(BancoEconcenter banco, ConvenioEdicao e, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(e.Nome)) throw new RegraNegocioException("Escreva o nome do convênio.");
        int? prazo = null;
        if (!string.IsNullOrWhiteSpace(e.Prazo))
        {
            if (!int.TryParse(e.Prazo.Trim(), out var p) || p < 0 || p > 365) throw new RegraNegocioException("Confira o prazo de pagamento (em dias, ex.: 30).");
            prazo = p;
        }
        var ans = Sql.Nulo(e.RegistroAns) as string;
        if (ans is not null && (ans.Length != 6 || !ans.All(char.IsDigit)))
            throw new RegraNegocioException("O registro ANS da operadora tem 6 números (ex.: 123456).");
        if (FormaEnvioGuias.Todas.All(f => f.Valor != e.FormaEnvio)) throw new RegraNegocioException("Escolha como enviar as guias.");
        (string, object?)[] p2 =
        [
            ("nome", e.Nome.Trim()), ("ans", ans), ("prest", Sql.Nulo(e.CodigoPrestador)), ("tiss", Sql.Nulo(e.VersaoTiss)),
            ("senha", e.ExigeSenha), ("prazo", prazo), ("envio", e.FormaEnvio), ("contato", Sql.Nulo(e.Contato)), ("obs", Sql.Nulo(e.Observacoes)),
        ];
        await using var con = await banco.AbrirAsync(ct);
        try
        {
            if (e.Id is null)
                return (await Sql.ScalarAsync<long?>(con, null, """
                    INSERT INTO econ.convenios (nome, registro_ans, codigo_prestador, versao_tiss, exige_senha, prazo_pagamento_dias, forma_envio, contato, observacoes)
                    VALUES (@nome, @ans, @prest, @tiss, @senha, @prazo, @envio, @contato, @obs) RETURNING id
                    """, ct, p2))!.Value;
            if (await Sql.ExecAsync(con, null, """
                    UPDATE econ.convenios SET nome = @nome, registro_ans = @ans, codigo_prestador = @prest, versao_tiss = @tiss, exige_senha = @senha,
                           prazo_pagamento_dias = @prazo, forma_envio = @envio, contato = @contato, observacoes = @obs
                     WHERE id = @id AND versao_linha = @v
                    """, ct, [.. p2, ("id", e.Id.Value), ("v", e.VersaoLinha)]) == 0)
                throw new ConflitoEdicaoException("convenios", e.Id.Value);
            return e.Id.Value;
        }
        catch (PostgresException ex) when (Sql.EhUnico(ex))
        {
            throw new RegraNegocioException($"Já existe um convênio ativo chamado \"{e.Nome.Trim()}\".");
        }
    }

    public static Task<int> AlternarAtivoAsync(BancoEconcenter banco, long id, int versao, bool ativo, CancellationToken ct = default) =>
        Linhas.AlternarAtivoAsync(banco, "convenios", id, versao, ativo, ct);

    /// <summary>Tabela de preços: todo exame cadastrado (não avulso) com o preço deste convênio, se houver.</summary>
    public static async Task<List<PrecoConvenio>> PrecosAsync(BancoEconcenter banco, long convenioId, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT e.id, e.nome, e.codigo_tuss, e.preco_particular, cp.id, cp.codigo_tuss, cp.valor
              FROM econ.exames e
              LEFT JOIN econ.convenio_precos cp ON cp.exame_id = e.id AND cp.convenio_id = @c AND cp.ativo
             WHERE e.ativo AND NOT e.avulso
             ORDER BY e.nome
            """, ("c", convenioId));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<PrecoConvenio>();
        while (await r.ReadAsync(ct))
            l.Add(new(r.GetInt64(0), r.GetString(1), r.Texto(2), r.GetDecimal(3), r.IsDBNull(4) ? null : r.GetInt64(4), r.Texto(5),
                      r.IsDBNull(6) ? null : r.GetDecimal(6)));
        return l;
    }

    /// <summary>
    /// Grava o valor e o código TUSS de um exame neste convênio (atualiza; só insere se ainda não havia).
    /// Valor vazio = tira da tabela (desativa; o exame volta a usar o preço particular nas novas marcações).
    /// </summary>
    public static async Task SalvarPrecoAsync(BancoEconcenter banco, long convenioId, long exameId, string? tuss, string? valorTexto,
                                              CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        if (string.IsNullOrWhiteSpace(valorTexto))
        {
            await Sql.ExecAsync(con, null, "UPDATE econ.convenio_precos SET ativo = false WHERE convenio_id = @c AND exame_id = @e AND ativo", ct,
                ("c", convenioId), ("e", exameId));
            return;
        }
        if (!Dinheiro.TentarLer(valorTexto, out var valor) || valor < 0) throw new RegraNegocioException("Confira o valor (ex.: 140,00).");
        var t = Sql.Nulo(tuss) as string;
        if (t is not null && (t.Length != 8 || !t.All(char.IsDigit))) throw new RegraNegocioException("O código TUSS tem 8 números (ex.: 40901122).");
        var n = await Sql.ExecAsync(con, null, """
            UPDATE econ.convenio_precos SET valor = @v, codigo_tuss = @t WHERE convenio_id = @c AND exame_id = @e AND ativo
            """, ct, ("v", valor), ("t", t), ("c", convenioId), ("e", exameId));
        if (n == 0)
            await Sql.ExecAsync(con, null, "INSERT INTO econ.convenio_precos (convenio_id, exame_id, codigo_tuss, valor) VALUES (@c, @e, @t, @v)", ct,
                ("c", convenioId), ("e", exameId), ("t", t), ("v", valor));
    }
}
