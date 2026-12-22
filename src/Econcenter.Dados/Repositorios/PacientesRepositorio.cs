using Econcenter.Core.Dominio;
using Npgsql;

namespace Econcenter.Dados.Repositorios;

public sealed record PacienteResumo(long Id, string Codigo, string Nome, string? Telefone, DateOnly? Nascimento, int Exames, DateTime? Ultimo, bool Ativo);

/// <summary>Um exame no histórico do paciente.</summary>
public sealed record ExameHistorico(long AtendimentoExameId, long AtendimentoId, string AtendimentoCodigo, DateTime DataHora, string Exame,
                                    string Status, long? LaudoId, string? LaudoStatus, bool BateComFiltro)
{
    public bool Futuro => DataHora > DateTime.Now && !StatusAtendimento.Realizado(Status);
}

public sealed record PacienteLinha(PacienteResumo Paciente, IReadOnlyList<ExameHistorico> Historico);

public sealed record FiltroPacientes
{
    public string? Texto { get; init; }
    public long? ExameId { get; init; }
    public DateOnly? De { get; init; }
    public DateOnly? Ate { get; init; }
    /// <summary>"" = todos; "voltaram" = 2+ exames; "desativados".</summary>
    public string Mostrar { get; init; } = "";
}

public sealed class PacienteEdicao
{
    public long? Id { get; set; }
    public string Codigo { get; set; } = "";
    public int VersaoLinha { get; set; }
    public string Nome { get; set; } = "";
    public string Nascimento { get; set; } = "";
    public string? Cpf { get; set; }
    public string? Telefone { get; set; }
    public bool Whatsapp { get; set; } = true;
    public string? Email { get; set; }
    public string? Cep { get; set; }
    public string? Logradouro { get; set; }
    public string? Numero { get; set; }
    public string? Complemento { get; set; }
    public string? Bairro { get; set; }
    public string? Cidade { get; set; }
    public string? Uf { get; set; }
    public string? Observacoes { get; set; }
    public bool Ativo { get; set; } = true;
}

public sealed record LaudoGuardado(string Exame, DateTime DataHora, string? LaudoCodigo, string? Status, string? Texto);

/// <summary>Pacientes: busca, "É esta pessoa?", lista com histórico, ficha e laudo guardado.</summary>
public static class PacientesRepositorio
{
    /// <summary>Busca da agenda: nome (sem acento), código (PAC-12, pac12…) ou telefone (3+ dígitos).</summary>
    public static async Task<List<PacienteResumo>> BuscarAsync(BancoEconcenter banco, string? texto, int limite = 8, CancellationToken ct = default)
    {
        var (nome, id, digitos) = Termos(texto);
        await using var con = await banco.AbrirAsync(ct);
        return await ResumosAsync(con, """
             WHERE p.ativo AND (@vazio
                OR econ.sem_acento(p.nome) LIKE '%' || econ.sem_acento(@n) || '%'
                OR p.id = @id::bigint
                OR (length(@dig) >= 3 AND econ.so_digitos(p.telefone) LIKE '%' || @dig || '%'))
            """, limite, ct, ("vazio", nome.Length == 0), ("n", nome), ("id", id), ("dig", digitos));
    }

    /// <summary>Antes de cadastrar um paciente novo: mesmo telefone (8 últimos dígitos) ou nome igual sem acento.</summary>
    public static async Task<List<PacienteResumo>> ParecidosAsync(BancoEconcenter banco, string? nome, string? telefone, CancellationToken ct = default)
    {
        var dig = Pessoas.Digitos(telefone);
        var n = Pessoas.NomeNormalizado(nome);
        if (dig.Length < 8 && n.Length < 4) return [];
        await using var con = await banco.AbrirAsync(ct);
        return await ResumosAsync(con, """
             WHERE p.ativo AND ((length(@dig) >= 8 AND right(econ.so_digitos(p.telefone), 8) = right(@dig, 8))
                OR (length(@n) >= 4 AND regexp_replace(econ.sem_acento(p.nome), '\s+', ' ', 'g') = @n))
            """, 5, ct, ("dig", dig), ("n", n));
    }

    private static (string Nome, long? Id, string Digitos) Termos(string? texto)
    {
        var t = (texto ?? "").Trim();
        long? id = Codigos.TentarLer(t, out var prefixo, out var n) && prefixo == Codigos.Paciente ? n : null;
        var dig = Pessoas.Digitos(t);
        return (t, id, dig.Length == t.Replace(" ", "").Replace("-", "").Replace("(", "").Replace(")", "").Length ? dig : "");
    }

    private static async Task<List<PacienteResumo>> ResumosAsync(NpgsqlConnection con, string where, int limite, CancellationToken ct,
                                                                 params (string, object?)[] p)
    {
        await using var c = Sql.Cmd(con, $"""
            SELECT p.id, p.codigo, p.nome, p.telefone, p.data_nascimento, p.ativo,
                   (SELECT count(*) FROM econ.atendimento_exames ae JOIN econ.atendimentos a ON a.id = ae.atendimento_id
                     WHERE a.paciente_id = p.id AND a.ativo AND ae.ativo AND a.status <> 'cancelado')::int,
                   (SELECT max(a.data_hora) FROM econ.atendimentos a WHERE a.paciente_id = p.id AND a.ativo AND a.status <> 'cancelado')
              FROM econ.pacientes p
              {where}
             ORDER BY p.nome, p.id
             LIMIT {limite}
            """, p);
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<PacienteResumo>();
        while (await r.ReadAsync(ct))
            l.Add(new(r.GetInt64(0), r.GetString(1), r.GetString(2), r.Texto(3), r.IsDBNull(4) ? null : r.GetFieldValue<DateOnly>(4),
                      r.GetInt32(6), r.IsDBNull(7) ? null : r.GetDateTime(7).ToLocalTime(), r.GetBoolean(5)));
        return l;
    }

    /// <summary>Tela Pacientes: cada linha é um paciente com todos os exames (mais recente primeiro).</summary>
    public static async Task<List<PacienteLinha>> ListarAsync(BancoEconcenter banco, FiltroPacientes f, int limite = 150, CancellationToken ct = default)
    {
        var (nome, id, digitos) = Termos(f.Texto);
        var filtroExame = f.ExameId is not null || f.De is not null || f.Ate is not null;
        await using var con = await banco.AbrirAsync(ct);
        var where = """
             WHERE (@desativados = NOT p.ativo)
               AND (@vazio OR econ.sem_acento(p.nome) LIKE '%' || econ.sem_acento(@n) || '%' OR p.id = @id::bigint
                    OR (length(@dig) >= 3 AND econ.so_digitos(p.telefone) LIKE '%' || @dig || '%'))
               AND (NOT @filtra OR EXISTS (
                    SELECT 1 FROM econ.atendimento_exames ae JOIN econ.atendimentos a ON a.id = ae.atendimento_id
                     WHERE a.paciente_id = p.id AND a.ativo AND ae.ativo AND a.status <> 'cancelado'
                       AND (@ex::bigint IS NULL OR ae.exame_id = @ex::bigint)
                       AND (@de::timestamptz IS NULL OR a.data_hora >= @de::timestamptz)
                       AND (@ate::timestamptz IS NULL OR a.data_hora < @ate::timestamptz)))
            """;
        var pacientes = await ResumosAsync(con, where, limite, ct,
            ("desativados", f.Mostrar == "desativados"), ("vazio", nome.Length == 0), ("n", nome), ("id", id), ("dig", digitos),
            ("filtra", filtroExame), ("ex", f.ExameId), ("de", Inicio(f.De)), ("ate", Inicio(f.Ate?.AddDays(1))));
        if (f.Mostrar == "voltaram") pacientes = pacientes.Where(p => p.Exames >= 2).ToList();
        if (pacientes.Count == 0) return [];

        var historico = await HistoricoAsync(con, pacientes.Select(p => p.Id).ToArray(), f, ct);
        return pacientes.Select(p => new PacienteLinha(p, historico.GetValueOrDefault(p.Id) ?? [])).ToList();
    }

    private static DateTime? Inicio(DateOnly? d) => d?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Local).ToUniversalTime();

    private static async Task<Dictionary<long, List<ExameHistorico>>> HistoricoAsync(NpgsqlConnection con, long[] pacientes, FiltroPacientes? f,
                                                                                    CancellationToken ct)
    {
        await using var c = Sql.Cmd(con, """
            SELECT a.paciente_id, ae.id, a.id, a.codigo, a.data_hora, coalesce(e.nome, ae.exame_avulso_nome), a.status, ae.exame_id,
                   l.id, l.status
              FROM econ.atendimentos a
              JOIN econ.atendimento_exames ae ON ae.atendimento_id = a.id AND ae.ativo
              LEFT JOIN econ.exames e ON e.id = ae.exame_id
              LEFT JOIN econ.laudos l ON l.atendimento_exame_id = ae.id AND l.ativo
             WHERE a.paciente_id = ANY(@p) AND a.ativo AND a.status <> 'cancelado'
             ORDER BY a.data_hora DESC, ae.numero
            """, ("p", pacientes));
        await using var r = await c.ExecuteReaderAsync(ct);
        var d = new Dictionary<long, List<ExameHistorico>>();
        var de = Inicio(f?.De);
        var ate = Inicio(f?.Ate?.AddDays(1));
        while (await r.ReadAsync(ct))
        {
            var quando = r.GetDateTime(4);
            long? exameId = r.IsDBNull(7) ? null : r.GetInt64(7);
            var bate = f is not null && (f.ExameId is not null || f.De is not null || f.Ate is not null)
                       && (f.ExameId is null || exameId == f.ExameId) && (de is null || quando >= de) && (ate is null || quando < ate);
            var pac = r.GetInt64(0);
            if (!d.TryGetValue(pac, out var l)) d[pac] = l = [];
            l.Add(new(r.GetInt64(1), r.GetInt64(2), r.GetString(3), quando.ToLocalTime(), r.GetString(5), r.GetString(6),
                      r.IsDBNull(8) ? null : r.GetInt64(8), r.Texto(9), bate));
        }
        return d;
    }

    public static async Task<(int Total, int Voltaram)> TotaisAsync(BancoEconcenter banco, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT count(*)::int,
                   count(*) FILTER (WHERE (SELECT count(*) FROM econ.atendimento_exames ae JOIN econ.atendimentos a ON a.id = ae.atendimento_id
                                            WHERE a.paciente_id = p.id AND a.ativo AND ae.ativo AND a.status <> 'cancelado') >= 2)::int
              FROM econ.pacientes p WHERE p.ativo
            """);
        await using var r = await c.ExecuteReaderAsync(ct);
        await r.ReadAsync(ct);
        return (r.GetInt32(0), r.GetInt32(1));
    }

    /// <summary>Ficha do paciente (dados para editar) + histórico.</summary>
    public static async Task<(PacienteEdicao Dados, List<ExameHistorico> Historico)?> ObterAsync(BancoEconcenter banco, long id, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        PacienteEdicao? p = null;
        await using (var c = Sql.Cmd(con, """
            SELECT id, codigo, versao_linha, nome, data_nascimento, cpf, telefone, whatsapp, email, cep, logradouro, numero, complemento,
                   bairro, cidade, uf, observacoes, ativo
              FROM econ.pacientes WHERE id = @id
            """, ("id", id)))
        await using (var r = await c.ExecuteReaderAsync(ct))
            if (await r.ReadAsync(ct))
                p = new PacienteEdicao
                {
                    Id = r.GetInt64(0), Codigo = r.GetString(1), VersaoLinha = r.GetInt32(2), Nome = r.GetString(3),
                    Nascimento = r.IsDBNull(4) ? "" : r.GetFieldValue<DateOnly>(4).ToString("dd/MM/yyyy"), Cpf = r.Texto(5), Telefone = r.Texto(6),
                    Whatsapp = r.GetBoolean(7), Email = r.Texto(8), Cep = r.Texto(9), Logradouro = r.Texto(10), Numero = r.Texto(11),
                    Complemento = r.Texto(12), Bairro = r.Texto(13), Cidade = r.Texto(14), Uf = r.Texto(15)?.Trim(), Observacoes = r.Texto(16),
                    Ativo = r.GetBoolean(17),
                };
        if (p is null) return null;
        var h = await HistoricoAsync(con, [id], null, ct);
        return (p, h.GetValueOrDefault(id) ?? []);
    }

    /// <summary>Novo ou edição (trava otimista). CPF repetido entre os ativos não entra. Retorna o id.</summary>
    public static async Task<long> SalvarAsync(BancoEconcenter banco, PacienteEdicao p, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(p.Nome)) throw new RegraNegocioException("Preencha o nome do paciente.");
        DateOnly? nasc = null;
        if (!string.IsNullOrWhiteSpace(p.Nascimento))
        {
            if (!Pessoas.TentarLerData(p.Nascimento, out var n)) throw new RegraNegocioException("Confira a data de nascimento (dd/mm/aaaa).");
            nasc = n;
        }
        var cpf = Pessoas.Digitos(p.Cpf);
        if (cpf.Length is > 0 and not 11) throw new RegraNegocioException("O CPF tem 11 números.");
        (string, object?)[] campos =
        [
            ("nome", Pessoas.FormatarNome(p.Nome)), ("nasc", nasc), ("cpf", cpf.Length == 0 ? null : cpf),
            ("tel", Sql.Nulo(Pessoas.FormatarTelefone(p.Telefone))), ("zap", p.Whatsapp), ("email", Sql.Nulo(p.Email)), ("cep", Sql.Nulo(p.Cep)),
            ("rua", Sql.Nulo(p.Logradouro)), ("num", Sql.Nulo(p.Numero)), ("comp", Sql.Nulo(p.Complemento)), ("bairro", Sql.Nulo(p.Bairro)),
            ("cidade", Sql.Nulo(p.Cidade)), ("uf", Sql.Nulo(p.Uf?.ToUpperInvariant())), ("obs", Sql.Nulo(p.Observacoes)),
        ];
        await using var con = await banco.AbrirAsync(ct);
        try
        {
            if (p.Id is null)
                return (await Sql.ScalarAsync<long?>(con, null, """
                    INSERT INTO econ.pacientes (nome, data_nascimento, cpf, telefone, whatsapp, email, cep, logradouro, numero, complemento,
                                                bairro, cidade, uf, observacoes)
                    VALUES (@nome, @nasc, @cpf, @tel, @zap, @email, @cep, @rua, @num, @comp, @bairro, @cidade, @uf, @obs) RETURNING id
                    """, ct, campos))!.Value;
            if (await Sql.ExecAsync(con, null, """
                    UPDATE econ.pacientes SET nome = @nome, data_nascimento = @nasc, cpf = @cpf, telefone = @tel, whatsapp = @zap, email = @email,
                           cep = @cep, logradouro = @rua, numero = @num, complemento = @comp, bairro = @bairro, cidade = @cidade, uf = @uf,
                           observacoes = @obs
                     WHERE id = @id AND versao_linha = @v
                    """, ct, [.. campos, ("id", p.Id.Value), ("v", p.VersaoLinha)]) == 0)
                throw new ConflitoEdicaoException("pacientes", p.Id.Value);
            return p.Id.Value;
        }
        catch (PostgresException ex) when (Sql.EhUnico(ex))
        {
            throw new RegraNegocioException("Já existe um paciente ativo com este CPF. Procure pelo CPF antes de cadastrar.");
        }
    }

    public static Task<int> AlternarAtivoAsync(BancoEconcenter banco, long id, int versao, bool ativo, CancellationToken ct = default) =>
        Linhas.AlternarAtivoAsync(banco, "pacientes", id, versao, ativo, ct);

    /// <summary>
    /// Texto do laudo guardado de um exame (sem imagens): o texto final ou a última versão.
    /// Antes de assinado, o texto só vem para quem faz ou assina laudo.
    /// </summary>
    public static async Task<LaudoGuardado?> LaudoAsync(BancoEconcenter banco, long atendimentoExameId, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT coalesce(e.nome, ae.exame_avulso_nome), a.data_hora, l.codigo, l.status,
                   CASE WHEN l.status IN ('assinado', 'entregue')
                          OR econ.usuario_pode(econ.usuario_atual(), 'ld_preencher') OR econ.usuario_pode(econ.usuario_atual(), 'ld_assinar')
                        THEN coalesce(l.texto_final, (SELECT v.texto_final FROM econ.laudo_versoes v WHERE v.laudo_id = l.id ORDER BY v.versao DESC LIMIT 1)) END
              FROM econ.atendimento_exames ae
              JOIN econ.atendimentos a ON a.id = ae.atendimento_id
              LEFT JOIN econ.exames e ON e.id = ae.exame_id
              LEFT JOIN econ.laudos l ON l.atendimento_exame_id = ae.id AND l.ativo
             WHERE ae.id = @id
            """, ("id", atendimentoExameId));
        await using var r = await c.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return new(r.GetString(0), r.GetDateTime(1).ToLocalTime(), r.Texto(2), r.Texto(3), r.Texto(4));
    }
}
