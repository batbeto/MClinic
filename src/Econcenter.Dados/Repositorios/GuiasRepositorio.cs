using Econcenter.Core.Dominio;
using Npgsql;

namespace Econcenter.Dados.Repositorios;

public sealed record GuiaLista(long Id, string Codigo, DateTime DataHora, long AtendimentoId, string AtendimentoCodigo, string PacienteCodigo,
                               string PacienteNome, long ConvenioId, string Convenio, string Exame, string? Tuss, string? Carteirinha,
                               DateOnly? Validade, string? Senha, string? NumeroOperadora, string Status, decimal Valor, decimal ValorGlosado,
                               decimal ValorPago, string? MotivoGlosa, string? RecursoTexto, long? LoteId, string? LoteCodigo, string? LoteStatus,
                               string? Solicitante, int VersaoLinha);

public sealed class GuiaEdicao
{
    public long Id { get; set; }
    public int VersaoLinha { get; set; }
    public string? Carteirinha { get; set; }
    public DateOnly? Validade { get; set; }
    public string? NumeroOperadora { get; set; }
    public string? Senha { get; set; }
    public string? Tuss { get; set; }
}

public sealed record LoteLista(long Id, string Codigo, long ConvenioId, string Convenio, DateOnly Competencia, string Status, int Guias,
                               decimal ValorTotal, decimal ValorPago, decimal ValorGlosado, string? Protocolo, DateTime? EnviadoEm,
                               int? PrazoDias, int VersaoLinha)
{
    /// <summary>Previsão de pagamento: enviado + prazo do convênio.</summary>
    public DateOnly? Previsao => EnviadoEm is { } e && PrazoDias is { } p ? DateOnly.FromDateTime(e.ToLocalTime()).AddDays(p) : null;
}

/// <summary>Guias SP/SADT: nascem da Agenda (V008) e seguem até paga/glosada.</summary>
public static class GuiasRepositorio
{
    private const string Select = """
        SELECT g.id, g.codigo, a.data_hora, a.id, a.codigo, p.codigo, p.nome, c.id, c.nome,
               coalesce(e.nome, ae.exame_avulso_nome, '—'), g.codigo_tuss, g.carteirinha, g.validade_carteirinha, g.senha,
               g.numero_guia_operadora, g.status, g.valor, g.valor_glosado, g.valor_pago, g.motivo_glosa, g.recurso_texto,
               l.id, l.codigo, l.status, m.nome, g.versao_linha
          FROM econ.guias g
          JOIN econ.atendimentos a ON a.id = g.atendimento_id
          JOIN econ.pacientes p    ON p.id = a.paciente_id
          JOIN econ.convenios c    ON c.id = g.convenio_id
          LEFT JOIN econ.atendimento_exames ae ON ae.id = g.atendimento_exame_id
          LEFT JOIN econ.exames e  ON e.id = ae.exame_id
          LEFT JOIN econ.lotes l   ON l.id = g.lote_id
          LEFT JOIN econ.medicos m ON m.id = a.medico_solicitante_id
        """;

    private static GuiaLista Ler(NpgsqlDataReader r) => new(
        r.GetInt64(0), r.GetString(1), r.GetDateTime(2).ToLocalTime(), r.GetInt64(3), r.GetString(4), r.GetString(5), r.GetString(6),
        r.GetInt64(7), r.GetString(8), r.GetString(9), r.Texto(10), r.Texto(11), r.IsDBNull(12) ? null : r.GetFieldValue<DateOnly>(12),
        r.Texto(13), r.Texto(14), r.GetString(15), r.GetDecimal(16), r.GetDecimal(17), r.GetDecimal(18), r.Texto(19), r.Texto(20),
        r.IsDBNull(21) ? null : r.GetInt64(21), r.Texto(22), r.Texto(23), r.Texto(24), r.GetInt32(25));

    /// <param name="status">null = todas; "glosas" = glosada, glosa parcial e em recurso.</param>
    public static async Task<List<GuiaLista>> ListarAsync(BancoEconcenter banco, string? status, long? convenioId, string? busca = null,
                                                          long? loteId = null, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, Select + """
             WHERE g.ativo
               AND (@st::text IS NULL OR g.status = @st::text OR (@st::text = 'glosas' AND g.status IN ('glosada', 'glosa_parcial', 'recurso')))
               AND (@cv::bigint IS NULL OR g.convenio_id = @cv::bigint)
               AND (@lote::bigint IS NULL OR g.lote_id = @lote::bigint)
               AND (@q::text IS NULL OR econ.sem_acento(p.nome) ILIKE '%' || econ.sem_acento(@q::text) || '%'
                    OR g.codigo ILIKE '%' || @q::text || '%' OR a.codigo ILIKE '%' || @q::text || '%')
             ORDER BY CASE g.status WHEN 'pendente' THEN 0 WHEN 'autorizada' THEN 1 WHEN 'realizada' THEN 2 WHEN 'recurso' THEN 3
                                    WHEN 'glosada' THEN 3 WHEN 'glosa_parcial' THEN 3 WHEN 'em_lote' THEN 4 WHEN 'enviada' THEN 5 ELSE 6 END,
                      a.data_hora DESC, g.id DESC
             LIMIT 500
            """, ("st", status), ("cv", convenioId), ("lote", loteId), ("q", Sql.Nulo(busca)));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<GuiaLista>();
        while (await r.ReadAsync(ct)) l.Add(Ler(r));
        return l;
    }

    public static GuiaEdicao ParaEdicao(GuiaLista g) => new()
    {
        Id = g.Id, VersaoLinha = g.VersaoLinha, Carteirinha = g.Carteirinha, Validade = g.Validade, NumeroOperadora = g.NumeroOperadora,
        Senha = g.Senha, Tuss = g.Tuss,
    };

    /// <summary>Editar dados da guia (carteirinha, validade, nº na operadora, senha, TUSS). Senha preenchida autoriza a guia pendente.</summary>
    public static async Task SalvarAsync(BancoEconcenter banco, GuiaEdicao e, CancellationToken ct = default)
    {
        var tuss = Sql.Nulo(e.Tuss) as string;
        if (tuss is not null && (tuss.Length != 8 || !tuss.All(char.IsDigit))) throw new RegraNegocioException("O código TUSS tem 8 números (ex.: 40901122).");
        await using var con = await banco.AbrirAsync(ct);
        if (await Sql.ExecAsync(con, null, """
                UPDATE econ.guias SET carteirinha = @cart, validade_carteirinha = @val, numero_guia_operadora = @num, senha = @senha, codigo_tuss = @tuss,
                       status = CASE WHEN status = 'pendente' AND @senha::text IS NOT NULL THEN 'autorizada' ELSE status END
                 WHERE id = @id AND versao_linha = @v AND ativo
                """, ct, ("cart", Sql.Nulo(e.Carteirinha)), ("val", e.Validade), ("num", Sql.Nulo(e.NumeroOperadora)), ("senha", Sql.Nulo(e.Senha)),
                ("tuss", tuss), ("id", e.Id), ("v", e.VersaoLinha)) == 0)
            throw new ConflitoEdicaoException("guias", e.Id);
    }

    /// <summary>"Registrar senha": aguardando autorização → autorizada.</summary>
    public static async Task RegistrarSenhaAsync(BancoEconcenter banco, long id, int versao, string? senha, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(senha)) throw new RegraNegocioException("Digite a senha de autorização que a operadora deu.");
        await Mudar(banco, id, versao, [StatusGuia.Pendente, StatusGuia.Autorizada], "status = 'autorizada', senha = @x", ct, ("x", senha.Trim()));
    }

    /// <summary>"Marcar realizada" (o exame foi feito). Quando o atendimento chega a Finalizou isso acontece sozinho.</summary>
    public static Task MarcarRealizadaAsync(BancoEconcenter banco, long id, int versao, CancellationToken ct = default) =>
        Mudar(banco, id, versao, [StatusGuia.Autorizada], "status = 'realizada'", ct);

    /// <summary>"Pôr no lote": entra no lote aberto do convênio no mês do atendimento (cria o lote se não houver).</summary>
    public static async Task<string> PorNoLoteAsync(BancoEconcenter banco, long id, int versao, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        long convenio;
        DateTime quando;
        string status;
        await using (var c = Sql.Cmd(con, tx, """
            SELECT g.convenio_id, a.data_hora, g.status FROM econ.guias g JOIN econ.atendimentos a ON a.id = g.atendimento_id
             WHERE g.id = @id AND g.versao_linha = @v AND g.ativo FOR UPDATE OF g
            """, ("id", id), ("v", versao)))
        await using (var r = await c.ExecuteReaderAsync(ct))
        {
            if (!await r.ReadAsync(ct)) throw new ConflitoEdicaoException("guias", id);
            (convenio, quando, status) = (r.GetInt64(0), r.GetDateTime(1).ToLocalTime(), r.GetString(2));
        }
        if (status != StatusGuia.Realizada) throw new RegraNegocioException("Só entra no lote a guia de exame já realizado.");
        var comp = Competencia.DoDia(DateOnly.FromDateTime(quando));
        var lote = await Sql.ScalarAsync<long?>(con, tx, """
            SELECT id FROM econ.lotes WHERE convenio_id = @c AND competencia = @comp AND status = 'aberto' AND ativo ORDER BY id LIMIT 1 FOR UPDATE
            """, ct, ("c", convenio), ("comp", comp))
            ?? (await Sql.ScalarAsync<long?>(con, tx, "INSERT INTO econ.lotes (convenio_id, competencia) VALUES (@c, @comp) RETURNING id", ct,
                    ("c", convenio), ("comp", comp)))!.Value;
        await Sql.ExecAsync(con, tx, "UPDATE econ.guias SET lote_id = @l, status = 'em_lote' WHERE id = @id", ct, ("l", lote), ("id", id));
        await LotesRepositorio.RecalcularAsync(con, tx, lote, ct);
        var codigo = await Sql.ScalarAsync<string>(con, tx, "SELECT codigo FROM econ.lotes WHERE id = @l", ct, ("l", lote));
        await tx.CommitAsync(ct);
        return codigo!;
    }

    /// <summary>Tira do lote ainda aberto (volta para realizada).</summary>
    public static async Task TirarDoLoteAsync(BancoEconcenter banco, long id, int versao, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        var lote = await Sql.ScalarAsync<long?>(con, tx, """
            SELECT g.lote_id FROM econ.guias g JOIN econ.lotes l ON l.id = g.lote_id
             WHERE g.id = @id AND g.versao_linha = @v AND g.ativo AND g.status = 'em_lote' AND l.status = 'aberto' FOR UPDATE OF g
            """, ct, ("id", id), ("v", versao))
            ?? throw new RegraNegocioException("Esta guia não está num lote aberto (o lote pode já ter sido enviado em outro computador).");
        await Sql.ExecAsync(con, tx, "UPDATE econ.guias SET lote_id = NULL, status = 'realizada' WHERE id = @id", ct, ("id", id));
        await LotesRepositorio.RecalcularAsync(con, tx, lote, ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>Retorno da operadora: guia paga inteira.</summary>
    public static Task RegistrarPagaAsync(BancoEconcenter banco, long id, int versao, CancellationToken ct = default) =>
        MudarERecalcular(banco, id, versao, [StatusGuia.Enviada, StatusGuia.Recurso, StatusGuia.Glosada, StatusGuia.GlosaParcial],
            "status = 'paga', valor_pago = valor, valor_glosado = 0, pago_em = current_date", ct);

    /// <summary>Retorno da operadora: glosa (total se o valor glosado for o valor da guia; parcial se menor).</summary>
    public static async Task RegistrarGlosaAsync(BancoEconcenter banco, long id, int versao, string? valorTexto, string? motivo, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(motivo)) throw new RegraNegocioException("Escreva o motivo que a operadora deu para a glosa.");
        if (!Dinheiro.TentarLer(valorTexto, out var glosado) || glosado <= 0) throw new RegraNegocioException("Digite o valor glosado (ex.: 130,00).");
        await MudarERecalcular(banco, id, versao, [StatusGuia.Enviada, StatusGuia.Recurso, StatusGuia.Paga, StatusGuia.Glosada, StatusGuia.GlosaParcial], """
            status = CASE WHEN @g >= valor THEN 'glosada' ELSE 'glosa_parcial' END,
            valor_glosado = least(@g, valor), valor_pago = valor - least(@g, valor), motivo_glosa = @m, pago_em = current_date
            """, ct, ("g", glosado), ("m", motivo.Trim()));
    }

    /// <summary>"Fazer recurso" da glosa: fica em recurso até a operadora responder (paga ou mantém a glosa).</summary>
    public static async Task RecursoAsync(BancoEconcenter banco, long id, int versao, string? texto, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(texto)) throw new RegraNegocioException("Escreva a justificativa do recurso (ex.: senha válida na data do exame).");
        await MudarERecalcular(banco, id, versao, [StatusGuia.Glosada, StatusGuia.GlosaParcial],
            "status = 'recurso', recurso_texto = @t, recurso_em = now()", ct, ("t", texto.Trim()));
    }

    /// <summary>Desfazer de uma ação da guia: volta exatamente os campos que a ação mudou.</summary>
    public static async Task VoltarAsync(BancoEconcenter banco, GuiaLista antes, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        var lotes = await Sql.ScalarAsync<long[]>(con, tx, "SELECT array_remove(ARRAY[lote_id, @l::bigint], NULL) FROM econ.guias WHERE id = @id FOR UPDATE", ct,
            ("id", antes.Id), ("l", antes.LoteId)) ?? [];
        await Sql.ExecAsync(con, tx, """
            UPDATE econ.guias SET status = @s, senha = @senha, lote_id = @l, valor_glosado = @vg, valor_pago = @vp, motivo_glosa = @m, recurso_texto = @rt,
                   pago_em = CASE WHEN @s IN ('paga', 'glosada', 'glosa_parcial') THEN pago_em END,
                   recurso_em = CASE WHEN @rt::text IS NULL THEN NULL ELSE recurso_em END
             WHERE id = @id
            """, ct, ("s", antes.Status), ("senha", antes.Senha), ("l", antes.LoteId), ("vg", antes.ValorGlosado), ("vp", antes.ValorPago),
            ("m", antes.MotivoGlosa), ("rt", antes.RecursoTexto), ("id", antes.Id));
        foreach (var l in lotes.Distinct()) await LotesRepositorio.RecalcularAsync(con, tx, l, ct);
        await tx.CommitAsync(ct);
    }

    private static async Task Mudar(BancoEconcenter banco, long id, int versao, string[] de, string set, CancellationToken ct, params (string, object?)[] p)
    {
        await using var con = await banco.AbrirAsync(ct);
        await MudarEm(con, null, id, versao, de, set, ct, p);
    }

    private static async Task MudarERecalcular(BancoEconcenter banco, long id, int versao, string[] de, string set, CancellationToken ct,
                                               params (string, object?)[] p)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        var lote = await MudarEm(con, tx, id, versao, de, set, ct, p);
        if (lote is { } l) await LotesRepositorio.RecalcularAsync(con, tx, l, ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>UPDATE com trava otimista e situação de partida conferida. Retorna o lote da guia.</summary>
    private static async Task<long?> MudarEm(NpgsqlConnection con, NpgsqlTransaction? tx, long id, int versao, string[] de, string set, CancellationToken ct,
                                             params (string, object?)[] p)
    {
        // "set" vem só das constantes deste arquivo, nunca da tela.
        await using var c = Sql.Cmd(con, tx, $"""
            UPDATE econ.guias SET {set} WHERE id = @id AND versao_linha = @v AND ativo AND status = ANY(@de) RETURNING lote_id
            """, [.. p, ("id", id), ("v", versao), ("de", de)]);
        await using var r = await c.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
        {
            await r.DisposeAsync();
            var atual = await Sql.ScalarAsync<string>(con, tx, "SELECT status FROM econ.guias WHERE id = @id AND versao_linha = @v", ct, ("id", id), ("v", versao));
            if (atual is null) throw new ConflitoEdicaoException("guias", id);
            throw new RegraNegocioException($"Esta guia está \"{StatusGuia.Rotulo(atual)}\" e não pode fazer isso agora.");
        }
        return r.IsDBNull(0) ? null : r.GetInt64(0);
    }
}

/// <summary>Lotes de faturamento por convênio e competência: aberto → enviado (protocolo) → pago / pago com glosa.</summary>
public static class LotesRepositorio
{
    public static async Task<List<LoteLista>> ListarAsync(BancoEconcenter banco, long? convenioId = null, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT l.id, l.codigo, c.id, c.nome, l.competencia, l.status,
                   (SELECT count(*) FROM econ.guias g WHERE g.lote_id = l.id AND g.ativo)::int,
                   l.valor_total, l.valor_pago,
                   coalesce((SELECT sum(g.valor_glosado) FROM econ.guias g WHERE g.lote_id = l.id AND g.ativo), 0),
                   l.protocolo, l.enviado_em, c.prazo_pagamento_dias, l.versao_linha
              FROM econ.lotes l JOIN econ.convenios c ON c.id = l.convenio_id
             WHERE l.ativo AND (@cv::bigint IS NULL OR l.convenio_id = @cv::bigint)
             ORDER BY l.status = 'aberto' DESC, l.competencia DESC, l.id DESC
             LIMIT 200
            """, ("cv", convenioId));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<LoteLista>();
        while (await r.ReadAsync(ct))
            l.Add(new(r.GetInt64(0), r.GetString(1), r.GetInt64(2), r.GetString(3), r.GetFieldValue<DateOnly>(4), r.GetString(5), r.GetInt32(6),
                      r.GetDecimal(7), r.GetDecimal(8), r.GetDecimal(9), r.Texto(10), r.DataHora(11), r.IsDBNull(12) ? null : r.GetInt32(12), r.GetInt32(13)));
        return l;
    }

    /// <summary>"Enviar": guarda o protocolo da operadora; as guias do lote passam para enviada.</summary>
    public static async Task EnviarAsync(BancoEconcenter banco, long id, int versao, string? protocolo, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(protocolo)) throw new RegraNegocioException("Digite o protocolo que a operadora deu ao receber o lote.");
        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        var guias = await Sql.ScalarAsync<long>(con, tx, "SELECT count(*) FROM econ.guias WHERE lote_id = @l AND ativo", ct, ("l", id));
        if (guias == 0) throw new RegraNegocioException("Este lote não tem guias.");
        if (await Sql.ExecAsync(con, tx, """
                UPDATE econ.lotes SET status = 'enviado', enviado_em = now(), protocolo = @p WHERE id = @id AND versao_linha = @v AND status = 'aberto'
                """, ct, ("p", protocolo.Trim()), ("id", id), ("v", versao)) == 0)
            throw new ConflitoEdicaoException("lotes", id);
        await Sql.ExecAsync(con, tx, "UPDATE econ.guias SET status = 'enviada' WHERE lote_id = @l AND ativo AND status = 'em_lote'", ct, ("l", id));
        await tx.CommitAsync(ct);
    }

    /// <summary>Desfazer do "Enviar" (enviou sem querer): volta para aberto e as guias para "no lote".</summary>
    public static async Task DesfazerEnvioAsync(BancoEconcenter banco, long id, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        var resolvidas = await Sql.ScalarAsync<long>(con, tx,
            "SELECT count(*) FROM econ.guias WHERE lote_id = @l AND ativo AND status <> 'enviada'", ct, ("l", id));
        if (resolvidas > 0) throw new RegraNegocioException("Não dá para desfazer: já há guia deste lote com retorno da operadora.");
        await Sql.ExecAsync(con, tx, "UPDATE econ.lotes SET status = 'aberto', enviado_em = NULL, protocolo = NULL WHERE id = @id AND status = 'enviado'", ct, ("id", id));
        await Sql.ExecAsync(con, tx, "UPDATE econ.guias SET status = 'em_lote' WHERE lote_id = @l AND ativo AND status = 'enviada'", ct, ("l", id));
        await tx.CommitAsync(ct);
    }

    /// <summary>
    /// Recalcula valor total e pago do lote. Depois de enviado: todas as guias com retorno → pago (sem glosa)
    /// ou pago com glosa; ainda falta retorno (ou há recurso) → enviado.
    /// </summary>
    internal static async Task RecalcularAsync(NpgsqlConnection con, NpgsqlTransaction tx, long loteId, CancellationToken ct)
    {
        await Sql.ExecAsync(con, tx, """
            UPDATE econ.lotes l SET
                   valor_total = x.total, valor_pago = x.pago,
                   status = CASE WHEN l.status = 'aberto' THEN 'aberto'
                                 WHEN x.n > 0 AND x.sem_retorno = 0 THEN CASE WHEN x.glosa > 0 THEN 'pago_parcial' ELSE 'pago' END
                                 ELSE 'enviado' END
              FROM (SELECT coalesce(sum(valor), 0) AS total, coalesce(sum(valor_pago), 0) AS pago, coalesce(sum(valor_glosado), 0) AS glosa,
                           count(*) AS n, count(*) FILTER (WHERE status NOT IN ('paga', 'glosada', 'glosa_parcial')) AS sem_retorno
                      FROM econ.guias WHERE lote_id = @l AND ativo) x
             WHERE l.id = @l
               AND (l.valor_total, l.valor_pago, l.status) IS DISTINCT FROM
                   (x.total, x.pago, CASE WHEN l.status = 'aberto' THEN 'aberto'
                                          WHEN x.n > 0 AND x.sem_retorno = 0 THEN CASE WHEN x.glosa > 0 THEN 'pago_parcial' ELSE 'pago' END
                                          ELSE 'enviado' END)
            """, ct, ("l", loteId));
    }
}
