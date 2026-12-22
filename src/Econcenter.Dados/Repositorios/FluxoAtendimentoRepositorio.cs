using Econcenter.Core.Dominio;
using Npgsql;

namespace Econcenter.Dados.Repositorios;

// =====================================================================================
// V007 (27/11/2026): status do atendimento automático, formas de pagamento e Recebido.
// =====================================================================================

public sealed record FormaPagamento(long Id, string Codigo, string Nome, int Ordem, bool Disponivel, bool Ativo, int VersaoLinha, int Usos);

/// <summary>Configurações › Formas de pagamento (permissão cfg_pagto). Remover = ativo false; Desativar = disponivel false.</summary>
public static class FormasPagamentoRepositorio
{
    /// <param name="soDisponiveis">true = só as que aparecem na Agenda.</param>
    public static async Task<List<FormaPagamento>> ListarAsync(BancoEconcenter banco, bool soDisponiveis = false, bool incluirRemovidas = false,
                                                               CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT f.id, f.codigo, f.nome, f.ordem, f.disponivel, f.ativo, f.versao_linha,
                   (SELECT count(*) FROM econ.atendimento_pagamentos pg WHERE pg.forma_pagamento_id = f.id AND pg.ativo)::int
              FROM econ.formas_pagamento f
             WHERE (@removidas OR f.ativo) AND (NOT @disp OR (f.disponivel AND f.ativo))
             ORDER BY f.ativo DESC, f.ordem, f.id
            """, ("removidas", incluirRemovidas), ("disp", soDisponiveis));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<FormaPagamento>();
        while (await r.ReadAsync(ct))
            l.Add(new(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetInt32(3), r.GetBoolean(4), r.GetBoolean(5), r.GetInt32(6), r.GetInt32(7)));
        return l;
    }

    private static string Normalizar(string? nome) => string.Join(' ', (nome ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private static async Task GarantirNomeAsync(NpgsqlConnection con, string nome, long? exceto, CancellationToken ct)
    {
        if (nome.Length == 0) throw new RegraNegocioException("Escreva o nome da forma de pagamento.");
        if (nome.Length > 40) throw new RegraNegocioException("Use no máximo 40 caracteres.");
        if (await Sql.ScalarAsync<long>(con, null,
                "SELECT count(*) FROM econ.formas_pagamento WHERE ativo AND lower(btrim(nome)) = lower(@n) AND (@x::bigint IS NULL OR id <> @x::bigint)",
                ct, ("n", nome), ("x", exceto)) > 0)
            throw new RegraNegocioException($"Já existe a forma \"{nome}\".");
    }

    /// <summary>Nova forma: entra no fim da lista e já disponível. Retorna o id.</summary>
    public static async Task<long> AdicionarAsync(BancoEconcenter banco, string nome, CancellationToken ct = default)
    {
        var n = Normalizar(nome);
        await using var con = await banco.AbrirAsync(ct);
        await GarantirNomeAsync(con, n, null, ct);
        return (await Sql.ScalarAsync<long?>(con, null, """
            INSERT INTO econ.formas_pagamento (nome, ordem)
            VALUES (@n, coalesce((SELECT max(ordem) FROM econ.formas_pagamento WHERE ativo), 0) + 1) RETURNING id
            """, ct, ("n", n)))!.Value;
    }

    public static async Task<int> RenomearAsync(BancoEconcenter banco, long id, int versao, string nome, CancellationToken ct = default)
    {
        var n = Normalizar(nome);
        await using var con = await banco.AbrirAsync(ct);
        await GarantirNomeAsync(con, n, id, ct);
        return await Sql.ScalarAsync<int?>(con, null,
            "UPDATE econ.formas_pagamento SET nome = @n WHERE id = @id AND versao_linha = @v RETURNING versao_linha", ct,
            ("n", n), ("id", id), ("v", versao)) ?? throw new ConflitoEdicaoException("formas_pagamento", id);
    }

    /// <summary>Ativar / Desativar = aparecer ou não na Agenda (disponivel). Nada é apagado.</summary>
    public static async Task<int> DisponivelAsync(BancoEconcenter banco, long id, int versao, bool disponivel, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        return await Sql.ScalarAsync<int?>(con, null,
            "UPDATE econ.formas_pagamento SET disponivel = @d WHERE id = @id AND versao_linha = @v RETURNING versao_linha", ct,
            ("d", disponivel), ("id", id), ("v", versao)) ?? throw new ConflitoEdicaoException("formas_pagamento", id);
    }

    /// <summary>Remover (ativo false) ou restaurar (Desfazer). Pagamentos já registrados continuam no histórico.</summary>
    public static async Task<int> RemoverAsync(BancoEconcenter banco, FormaPagamento f, bool remover, CancellationToken ct = default)
    {
        if (!remover)
        {
            await using var con = await banco.AbrirAsync(ct);
            await GarantirNomeAsync(con, f.Nome, f.Id, ct);
        }
        return await Linhas.AlternarAtivoAsync(banco, "formas_pagamento", f.Id, f.VersaoLinha, !remover, ct);
    }

    /// <summary>↑ ↓ entre as formas não removidas.</summary>
    public static async Task MoverAsync(BancoEconcenter banco, long id, int passo, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        var ids = new List<long>();
        await using (var c = Sql.Cmd(con, tx, "SELECT id FROM econ.formas_pagamento WHERE ativo ORDER BY ordem, id FOR UPDATE"))
        await using (var r = await c.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) ids.Add(r.GetInt64(0));
        var i = ids.IndexOf(id);
        var j = i + passo;
        if (i < 0 || j < 0 || j >= ids.Count) return;
        (ids[i], ids[j]) = (ids[j], ids[i]);
        for (var k = 0; k < ids.Count; k++)
            await Sql.ExecAsync(con, tx, "UPDATE econ.formas_pagamento SET ordem = @o WHERE id = @id AND ordem IS DISTINCT FROM @o", ct,
                ("o", k + 1), ("id", ids[k]));
        await tx.CommitAsync(ct);
    }
}

public sealed record PagamentoAtendimento(long Id, string Codigo, long AtendimentoId, long FormaId, string Forma, decimal Valor, DateTime PagoEm, int VersaoLinha);

/// <summary>"Registrar pagamento" / "Desfazer pagamento" da Agenda (só particular; convênio é cobrado depois).</summary>
public static class PagamentosRepositorio
{
    /// <summary>Pagamentos ativos dos atendimentos (por atendimento).</summary>
    public static async Task<Dictionary<long, List<PagamentoAtendimento>>> DosAtendimentosAsync(BancoEconcenter banco, IEnumerable<long> atendimentos,
                                                                                               CancellationToken ct = default)
    {
        var ids = atendimentos.Distinct().ToArray();
        var d = new Dictionary<long, List<PagamentoAtendimento>>();
        if (ids.Length == 0) return d;
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT pg.id, pg.codigo, pg.atendimento_id, f.id, f.nome, pg.valor, pg.pago_em, pg.versao_linha
              FROM econ.atendimento_pagamentos pg JOIN econ.formas_pagamento f ON f.id = pg.forma_pagamento_id
             WHERE pg.ativo AND pg.atendimento_id = ANY(@ids) ORDER BY pg.pago_em
            """, ("ids", ids));
        await using var r = await c.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var p = new PagamentoAtendimento(r.GetInt64(0), r.GetString(1), r.GetInt64(2), r.GetInt64(3), r.GetString(4), r.GetDecimal(5),
                                             r.GetDateTime(6).ToLocalTime(), r.GetInt32(7));
            if (!d.TryGetValue(p.AtendimentoId, out var l)) d[p.AtendimentoId] = l = [];
            l.Add(p);
        }
        return d;
    }

    /// <summary>Registra o pagamento (forma disponível + valor maior que zero). Retorna o id.</summary>
    public static async Task<long> RegistrarAsync(BancoEconcenter banco, long atendimentoId, long formaId, string valorTexto, CancellationToken ct = default)
    {
        if (!Dinheiro.TentarLer(valorTexto, out var valor) || valor <= 0) throw new RegraNegocioException("Digite um valor maior que zero.");
        await using var con = await banco.AbrirAsync(ct);
        var (forma, status) = await LerAtendimentoAsync(con, atendimentoId, ct);
        if (!StatusAtendimento.PodeRegistrarPagamento(forma, status))
            throw new RegraNegocioException(forma == "convenio" ? "Convênio não tem pagamento no balcão: é cobrado depois." : "Este atendimento está cancelado.");
        try
        {
            return (await Sql.ScalarAsync<long?>(con, null,
                "INSERT INTO econ.atendimento_pagamentos (atendimento_id, forma_pagamento_id, valor) VALUES (@a, @f, @v) RETURNING id", ct,
                ("a", atendimentoId), ("f", formaId), ("v", valor)))!.Value;
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.CheckViolation)
        {
            throw new RegraNegocioException("Forma de pagamento indisponível. Veja Configurações › Formas de pagamento.");
        }
    }

    /// <summary>"Desfazer pagamento" = ativo false (fica no histórico). Retorna a nova versão.</summary>
    public static Task<int> DesfazerAsync(BancoEconcenter banco, long pagamentoId, int versao, CancellationToken ct = default) =>
        Linhas.AlternarAtivoAsync(banco, "atendimento_pagamentos", pagamentoId, versao, false, ct);

    /// <summary>Volta um pagamento desfeito (o Desfazer do Desfazer).</summary>
    public static Task<int> RestaurarAsync(BancoEconcenter banco, long pagamentoId, int versao, CancellationToken ct = default) =>
        Linhas.AlternarAtivoAsync(banco, "atendimento_pagamentos", pagamentoId, versao, true, ct);

    private static async Task<(string Forma, string Status)> LerAtendimentoAsync(NpgsqlConnection con, long id, CancellationToken ct)
    {
        await using var c = Sql.Cmd(con, "SELECT forma_pagamento, status FROM econ.atendimentos WHERE id = @id AND ativo", ("id", id));
        await using var r = await c.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) throw new RegraNegocioException("Atendimento não encontrado.");
        return (r.GetString(0), r.GetString(1));
    }
}

/// <summary>Um paciente na fila "A laudar hoje".</summary>
public sealed record ItemFilaLaudo(long AtendimentoId, string AtendimentoCodigo, DateTime DataHora, bool Urgencia, string Status, int? Ordem,
                                   long PacienteId, string PacienteCodigo, string PacienteNome, DateTime? ChegouEm, IReadOnlyList<string> Exames,
                                   int ExamesProntos);

/// <summary>
/// Tela de Laudos: atendimentos do dia em Aguardando · Atendendo · Laudo (a fila) e Finalizou ("Finalizados hoje", para rever).
/// A tela separa pelo status; é a mesma linha do banco da Agenda.
/// </summary>
public static class FilaLaudosRepositorio
{
    public static async Task<List<ItemFilaLaudo>> HojeAsync(BancoEconcenter banco, DateOnly hoje, CancellationToken ct = default)
    {
        var de = hoje.ToDateTime(TimeOnly.MinValue, DateTimeKind.Local).ToUniversalTime();
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT a.id, a.codigo, a.data_hora, a.urgencia, a.status, a.ordem_fila_laudo, p.id, p.codigo, p.nome,
                   CASE WHEN a.status = 'aguardando' THEN a.status_em END,
                   (SELECT array_agg(coalesce(e.nome, ae.exame_avulso_nome) ORDER BY ae.numero)
                      FROM econ.atendimento_exames ae LEFT JOIN econ.exames e ON e.id = ae.exame_id
                     WHERE ae.atendimento_id = a.id AND ae.ativo),
                   (SELECT count(*) FROM econ.atendimento_exames ae JOIN econ.laudos l ON l.atendimento_exame_id = ae.id AND l.ativo
                     WHERE ae.atendimento_id = a.id AND ae.ativo AND l.status <> 'rascunho')::int
              FROM econ.atendimentos a JOIN econ.pacientes p ON p.id = a.paciente_id
             WHERE a.ativo AND a.status = ANY(@st) AND a.data_hora >= @de AND a.data_hora < @ate
             ORDER BY a.status = 'finalizado', a.ordem_fila_laudo NULLS LAST, a.urgencia DESC, a.data_hora, a.id
            """, ("st", (string[])[.. StatusAtendimento.NaFilaDeLaudos, StatusAtendimento.Finalizado]), ("de", de), ("ate", de.AddDays(1)));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<ItemFilaLaudo>();
        while (await r.ReadAsync(ct))
            l.Add(new(r.GetInt64(0), r.GetString(1), r.GetDateTime(2).ToLocalTime(), r.GetBoolean(3), r.GetString(4),
                      r.IsDBNull(5) ? null : r.GetInt32(5), r.GetInt64(6), r.GetString(7), r.GetString(8),
                      r.IsDBNull(9) ? null : r.GetDateTime(9).ToLocalTime(), r.IsDBNull(10) ? [] : r.GetFieldValue<string[]>(10), r.GetInt32(11)));
        return l;
    }

    /// <summary>‹ › reordena a fila (grava ordem_fila_laudo de todos, na nova ordem).</summary>
    public static async Task ReordenarAsync(BancoEconcenter banco, IReadOnlyList<long> atendimentosNaOrdem, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        for (var i = 0; i < atendimentosNaOrdem.Count; i++)
            await Sql.ExecAsync(con, tx, "UPDATE econ.atendimentos SET ordem_fila_laudo = @o WHERE id = @id AND ordem_fila_laudo IS DISTINCT FROM @o", ct,
                ("o", i + 1), ("id", atendimentosNaOrdem[i]));
        await tx.CommitAsync(ct);
    }
}

public sealed record ProximoPaciente(long AtendimentoId, DateTime DataHora, string PacienteNome, bool Urgencia, string Exames, string Status,
                                     DateOnly? Nascimento = null, string? Aviso = null);

public sealed record ResumoDoDia
{
    public int ExamesHoje { get; init; }
    public int ExamesFeitos { get; init; }
    public IReadOnlyList<string> Aguardando { get; init; } = [];
    public IReadOnlyList<string> Atendendo { get; init; } = [];
    public int ExamesParaAssinar { get; init; }
    public IReadOnlyList<string> ParaAssinar { get; init; } = [];
    /// <summary>econ.recebido_por_forma(hoje, hoje): só atendimentos Finalizou e pagos.</summary>
    public IReadOnlyList<(string Forma, long Atendimentos, decimal Total)> RecebidoPorForma { get; init; } = [];
    /// <summary>vw_pago_nao_finalizado do dia: pago e ainda não finalizado (aviso no cartão).</summary>
    public IReadOnlyList<(string Paciente, decimal Valor)> PagoNaoFinalizado { get; init; } = [];
    public IReadOnlyList<ProximoPaciente> Proximos { get; init; } = [];
    /// <summary>Laudos corrigidos depois de enviados: o paciente ainda tem a versão antiga.</summary>
    public IReadOnlyList<(long AtendimentoId, string Paciente, DateTime DataHora)> Corrigidos { get; init; } = [];

    public decimal Recebido => RecebidoPorForma.Sum(x => x.Total);
    public long AtendimentosRecebidos => RecebidoPorForma.Sum(x => x.Atendimentos);
}

/// <summary>Início: cartões do dia, próximos pacientes e Recebido — tudo do banco.</summary>
public static class InicioRepositorio
{
    public static async Task<ResumoDoDia> ResumoAsync(BancoEconcenter banco, DateOnly hoje, CancellationToken ct = default)
    {
        var de = hoje.ToDateTime(TimeOnly.MinValue, DateTimeKind.Local).ToUniversalTime();
        await using var con = await banco.AbrirAsync(ct);

        var hojeLista = new List<(long Id, DateTime Quando, string Nome, bool Urg, string Status, string[] Exames, long Paciente, DateOnly? Nasc)>();
        await using (var c = Sql.Cmd(con, """
            SELECT a.id, a.data_hora, p.nome, a.urgencia, a.status,
                   coalesce((SELECT array_agg(coalesce(e.nome, ae.exame_avulso_nome) ORDER BY ae.numero)
                               FROM econ.atendimento_exames ae LEFT JOIN econ.exames e ON e.id = ae.exame_id
                              WHERE ae.atendimento_id = a.id AND ae.ativo), '{}'),
                   p.id, p.data_nascimento
              FROM econ.atendimentos a JOIN econ.pacientes p ON p.id = a.paciente_id
             WHERE a.ativo AND a.status NOT IN ('cancelado', 'faltou') AND a.data_hora >= @de AND a.data_hora < @ate
             ORDER BY a.data_hora, a.id
            """, ("de", de), ("ate", de.AddDays(1))))
        await using (var r = await c.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
                hojeLista.Add((r.GetInt64(0), r.GetDateTime(1).ToLocalTime(), r.GetString(2), r.GetBoolean(3), r.GetString(4), r.GetFieldValue<string[]>(5),
                    r.GetInt64(6), r.IsDBNull(7) ? null : r.GetFieldValue<DateOnly>(7)));

        var recebido = new List<(string, long, decimal)>();
        await using (var c = Sql.Cmd(con, "SELECT forma_pagamento, atendimentos, total FROM econ.recebido_por_forma(@d, @d)", ("d", hoje)))
        await using (var r = await c.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) recebido.Add((r.GetString(0), r.GetInt64(1), r.GetDecimal(2)));

        var pendente = new List<(string, decimal)>();
        await using (var c = Sql.Cmd(con, "SELECT paciente_nome, valor FROM econ.vw_pago_nao_finalizado WHERE dia = @d ORDER BY paciente_nome", ("d", hoje)))
        await using (var r = await c.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) pendente.Add((r.GetString(0), r.GetDecimal(1)));

        var corrigidos = new List<(long, string, DateTime)>();
        await using (var c = Sql.Cmd(con, """
            SELECT a.id, p.nome, a.data_hora FROM econ.atendimentos a JOIN econ.pacientes p ON p.id = a.paciente_id
             WHERE a.ativo AND EXISTS (SELECT 1 FROM econ.laudos l JOIN econ.atendimento_exames ae ON ae.id = l.atendimento_exame_id
                    WHERE ae.atendimento_id = a.id AND ae.ativo AND l.ativo AND l.status = 'assinado'
                      AND l.assinado_em > (SELECT max(m.enviada_em) FROM econ.mensagens m
                                            WHERE m.atendimento_id = a.id AND m.tipo IN ('laudo', 'resultado') AND m.status <> 'falhou'))
             ORDER BY a.data_hora DESC LIMIT 20
            """))
        await using (var r = await c.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) corrigidos.Add((r.GetInt64(0), r.GetString(1), r.GetDateTime(2).ToLocalTime()));

        var avisos = NomesParecidos.Avisos(hojeLista.Select(a => (a.Paciente, a.Nome, a.Nasc)));
        // nos cartões, só o primeiro nome; quando há outro igual hoje, o nome inteiro
        string Primeiro(string nome) => hojeLista.Where(a => a.Nome.Split(' ', 2)[0] == nome.Split(' ', 2)[0]).Select(a => a.Paciente).Distinct().Count() > 1
            ? nome : nome.Split(' ', 2)[0];
        var laudo = hojeLista.Where(a => a.Status == StatusAtendimento.Laudo).ToList();
        return new ResumoDoDia
        {
            ExamesHoje = hojeLista.Sum(a => a.Exames.Length),
            ExamesFeitos = hojeLista.Where(a => a.Status is StatusAtendimento.Laudo or StatusAtendimento.Finalizado).Sum(a => a.Exames.Length),
            Aguardando = hojeLista.Where(a => a.Status == StatusAtendimento.Aguardando).Select(a => Primeiro(a.Nome)).ToList(),
            Atendendo = hojeLista.Where(a => a.Status == StatusAtendimento.Atendendo).Select(a => Primeiro(a.Nome)).ToList(),
            ExamesParaAssinar = laudo.Sum(a => a.Exames.Length),
            ParaAssinar = laudo.Select(a => Primeiro(a.Nome)).ToList(),
            RecebidoPorForma = recebido,
            PagoNaoFinalizado = pendente,
            Corrigidos = corrigidos,
            Proximos = hojeLista.Where(a => a.Status != StatusAtendimento.Finalizado)
                .Select(a => new ProximoPaciente(a.Id, a.Quando, a.Nome, a.Urg, string.Join(", ", a.Exames), a.Status,
                    a.Nasc, avisos.GetValueOrDefault(a.Paciente))).ToList(),
        };
    }
}
