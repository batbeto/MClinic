using System.Text.Json;
using Econcenter.Core.Dominio;
using Npgsql;

namespace Econcenter.Dados.Repositorios;

public sealed record ExameDoAtendimento(long Id, int Numero, string Codigo, long? ExameId, string Nome, bool Avulso, int? DuracaoMin, decimal Valor);

public sealed record AtendimentoAgenda
{
    public long Id { get; init; }
    public string Codigo { get; init; } = "";
    /// <summary>Data e hora locais (fuso deste computador).</summary>
    public DateTime DataHora { get; init; }
    public long PacienteId { get; init; }
    public string PacienteCodigo { get; init; } = "";
    public string PacienteNome { get; init; } = "";
    public string? Telefone { get; init; }
    public IReadOnlyList<ExameDoAtendimento> Exames { get; init; } = [];
    public string FormaPagamento { get; init; } = "particular";
    public long? ConvenioId { get; init; }
    public string? ConvenioNome { get; init; }
    public string? Carteirinha { get; init; }
    public string? SenhaAutorizacao { get; init; }
    public long? MedicoId { get; init; }
    public string? MedicoNome { get; init; }
    public string Status { get; init; } = StatusAtendimento.Agendado;
    public bool Urgencia { get; init; }
    public int VersaoLinha { get; init; }

    public int DuracaoEstimada => RegrasAgenda.DuracaoEstimada(Exames.Select(e => e.DuracaoMin));
    public decimal Total => Exames.Sum(e => e.Valor);
    public string Pagamento => FormaPagamento == "convenio" ? ConvenioNome ?? "Convênio" : FormaPagamento == "cortesia" ? "Cortesia" : "Particular";
}

/// <summary>Exame escolhido no formulário: do cadastro (ExameId) ou digitado no balcão (Avulso).</summary>
public sealed record ExameEscolhido(long? ExameId, string? Avulso = null);

/// <summary>"Marcar horário" / "Encaixar urgência" / "Editar horário".</summary>
public sealed class MarcacaoEdicao
{
    public long? Id { get; set; }
    public int VersaoLinha { get; set; }
    public long? PacienteId { get; set; }
    /// <summary>Paciente novo: cadastrado na mesma transação do atendimento (grava os dois ou nenhum).</summary>
    public bool PacienteNovo { get; set; }
    public string? NovoNome { get; set; }
    public string? NovoTelefone { get; set; }
    public DateOnly? NovoNascimento { get; set; }
    public DateTime DataHora { get; set; }
    public List<ExameEscolhido> Exames { get; set; } = [];
    public string FormaPagamento { get; set; } = "particular";
    public long? ConvenioId { get; set; }
    public string? Carteirinha { get; set; }
    public string? SenhaAutorizacao { get; set; }
    public long? MedicoId { get; set; }
    public bool Urgencia { get; set; }
    public string? Status { get; set; }
}

public sealed record ResultadoMarcacao(long AtendimentoId, string AtendimentoCodigo, long PacienteId, string PacienteCodigo, bool PacienteCriado);

public sealed record ItemHistorico(DateTime Quando, string Texto);

/// <summary>Agenda (dia/semana), marcar, encaixar urgência, editar, cancelar com Desfazer e histórico.</summary>
public static class AgendaRepositorio
{
    private const string SelectAtendimentos = """
        SELECT a.id, a.codigo, a.data_hora, p.id, p.codigo, p.nome, p.telefone, a.forma_pagamento, a.convenio_id, c.nome,
               a.carteirinha, a.senha_autorizacao, a.medico_solicitante_id, m.nome, a.status, a.urgencia, a.versao_linha
          FROM econ.atendimentos a
          JOIN econ.pacientes p ON p.id = a.paciente_id
          LEFT JOIN econ.convenios c ON c.id = a.convenio_id
          LEFT JOIN econ.medicos m ON m.id = a.medico_solicitante_id
        """;

    /// <summary>Atendimentos (não cancelados) entre duas datas locais, inclusive.</summary>
    public static async Task<List<AtendimentoAgenda>> PeriodoAsync(BancoEconcenter banco, DateOnly de, DateOnly ate, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        return await LerAsync(con, SelectAtendimentos + """
             WHERE a.ativo AND a.status <> 'cancelado' AND a.data_hora >= @de AND a.data_hora < @ate
             ORDER BY a.data_hora, a.id
            """, ct, ("de", Utc(de)), ("ate", Utc(ate.AddDays(1))));
    }

    public static async Task<AtendimentoAgenda?> ObterAsync(BancoEconcenter banco, long id, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        return (await LerAsync(con, SelectAtendimentos + " WHERE a.id = @id", ct, ("id", id))).SingleOrDefault();
    }

    private static DateTime Utc(DateOnly d) => d.ToDateTime(TimeOnly.MinValue, DateTimeKind.Local).ToUniversalTime();

    private static async Task<List<AtendimentoAgenda>> LerAsync(NpgsqlConnection con, string sql, CancellationToken ct, params (string, object?)[] p)
    {
        var lista = new List<AtendimentoAgenda>();
        await using (var c = Sql.Cmd(con, sql, p))
        await using (var r = await c.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
                lista.Add(new AtendimentoAgenda
                {
                    Id = r.GetInt64(0), Codigo = r.GetString(1), DataHora = r.GetDateTime(2).ToLocalTime(), PacienteId = r.GetInt64(3),
                    PacienteCodigo = r.GetString(4), PacienteNome = r.GetString(5), Telefone = r.Texto(6), FormaPagamento = r.GetString(7),
                    ConvenioId = r.IsDBNull(8) ? null : r.GetInt64(8), ConvenioNome = r.Texto(9), Carteirinha = r.Texto(10),
                    SenhaAutorizacao = r.Texto(11), MedicoId = r.IsDBNull(12) ? null : r.GetInt64(12), MedicoNome = r.Texto(13),
                    Status = r.GetString(14), Urgencia = r.GetBoolean(15), VersaoLinha = r.GetInt32(16),
                });
        if (lista.Count == 0) return lista;

        var exames = new Dictionary<long, List<ExameDoAtendimento>>();
        await using (var c = Sql.Cmd(con, """
            SELECT ae.atendimento_id, ae.id, ae.numero, ae.codigo, ae.exame_id, coalesce(e.nome, ae.exame_avulso_nome),
                   coalesce(e.avulso, ae.exame_id IS NULL), e.duracao_estimada_min, ae.valor
              FROM econ.atendimento_exames ae LEFT JOIN econ.exames e ON e.id = ae.exame_id
             WHERE ae.ativo AND ae.atendimento_id = ANY(@ids)
             ORDER BY ae.atendimento_id, ae.numero
            """, ("ids", lista.Select(a => a.Id).ToArray())))
        await using (var r = await c.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
            {
                var at = r.GetInt64(0);
                if (!exames.TryGetValue(at, out var l)) exames[at] = l = [];
                l.Add(new(r.GetInt64(1), r.GetInt16(2), r.GetString(3), r.IsDBNull(4) ? null : r.GetInt64(4), r.GetString(5), r.GetBoolean(6),
                          r.IsDBNull(7) ? null : r.GetInt16(7), r.GetDecimal(8)));
            }
        return lista.Select(a => a with { Exames = exames.GetValueOrDefault(a.Id) ?? [] }).ToList();
    }

    /// <summary>
    /// Marca o horário. Paciente novo é cadastrado na mesma transação (grava os dois ou nenhum).
    /// Exame digitado no balcão vira um exame "avulso" no cadastro (preço a definir).
    /// </summary>
    public static async Task<ResultadoMarcacao> MarcarAsync(BancoEconcenter banco, MarcacaoEdicao m, CancellationToken ct = default)
    {
        Validar(m);
        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);

        long pacienteId;
        string pacienteCodigo;
        if (m.PacienteNovo)
        {
            await using var c = Sql.Cmd(con, tx, """
                INSERT INTO econ.pacientes (nome, telefone, data_nascimento) VALUES (@n, @t, @d) RETURNING id, codigo
                """, ("n", Pessoas.FormatarNome(m.NovoNome)), ("t", Pessoas.FormatarTelefone(m.NovoTelefone)), ("d", m.NovoNascimento));
            await using var r = await c.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            (pacienteId, pacienteCodigo) = (r.GetInt64(0), r.GetString(1));
        }
        else
        {
            pacienteId = m.PacienteId!.Value;
            pacienteCodigo = await Sql.ScalarAsync<string>(con, tx, "SELECT codigo FROM econ.pacientes WHERE id = @id AND ativo", ct, ("id", pacienteId))
                ?? throw new RegraNegocioException("Este paciente está desativado. Ative o cadastro em Pacientes antes de marcar.");
        }

        long atId;
        string atCodigo;
        await using (var c = Sql.Cmd(con, tx, """
            INSERT INTO econ.atendimentos (paciente_id, data_hora, urgencia, status, medico_solicitante_id, forma_pagamento, convenio_id,
                                           carteirinha, senha_autorizacao)
            VALUES (@p, @dh, @u, @s, @m, @f, @c, @cart, @senha) RETURNING id, codigo
            """, Campos(m, pacienteId)))
        await using (var r = await c.ExecuteReaderAsync(ct))
        {
            await r.ReadAsync(ct);
            (atId, atCodigo) = (r.GetInt64(0), r.GetString(1));
        }

        short numero = 0;
        foreach (var e in m.Exames)
            await InserirExameAsync(con, tx, atId, ++numero, e, m, ct);

        await tx.CommitAsync(ct);
        return new(atId, atCodigo, pacienteId, pacienteCodigo, m.PacienteNovo);
    }

    /// <summary>"Salvar alteração" do lápis. Exames iguais continuam; os tirados são desativados; os novos entram com número seguinte.</summary>
    public static async Task<int> AlterarAsync(BancoEconcenter banco, MarcacaoEdicao m, CancellationToken ct = default)
    {
        if (m.Id is null) throw new ArgumentException("Atendimento sem id.");
        Validar(m, edicao: true);
        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        var nova = await Sql.ScalarAsync<int?>(con, tx, """
            UPDATE econ.atendimentos SET data_hora = @dh, urgencia = @u, status = coalesce(@s, status), medico_solicitante_id = @m,
                   forma_pagamento = @f, convenio_id = @c, carteirinha = @cart, senha_autorizacao = @senha
             WHERE id = @id AND versao_linha = @v AND status <> 'cancelado'
            RETURNING versao_linha
            """, ct, [.. Campos(m, m.PacienteId ?? 0, statusNovo: m.Status), ("id", m.Id.Value), ("v", m.VersaoLinha)])
            ?? throw new ConflitoEdicaoException("atendimentos", m.Id.Value);

        var atuais = new List<(long Id, long? ExameId, string Nome)>();
        await using (var c = Sql.Cmd(con, tx, """
            SELECT ae.id, ae.exame_id, coalesce(e.nome, ae.exame_avulso_nome)
              FROM econ.atendimento_exames ae LEFT JOIN econ.exames e ON e.id = ae.exame_id
             WHERE ae.atendimento_id = @a AND ae.ativo ORDER BY ae.numero
            """, ("a", m.Id.Value)))
        await using (var r = await c.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) atuais.Add((r.GetInt64(0), r.IsDBNull(1) ? null : r.GetInt64(1), r.GetString(2)));

        var sobram = atuais.ToList();
        var novos = new List<ExameEscolhido>();
        foreach (var e in m.Exames)
        {
            var igual = sobram.FirstOrDefault(x => e.ExameId is not null ? x.ExameId == e.ExameId
                                                   : Pessoas.NomeNormalizado(x.Nome) == Pessoas.NomeNormalizado(e.Avulso));
            if (igual.Id != 0) sobram.Remove(igual);
            else novos.Add(e);
        }
        foreach (var x in sobram)
            await Sql.ExecAsync(con, tx, "UPDATE econ.atendimento_exames SET ativo = false WHERE id = @id", ct, ("id", x.Id));
        var numero = await Sql.ScalarAsync<short>(con, tx,
            "SELECT coalesce(max(numero), 0) FROM econ.atendimento_exames WHERE atendimento_id = @a", ct, ("a", m.Id.Value));
        foreach (var e in novos)
            await InserirExameAsync(con, tx, m.Id.Value, ++numero, e, m, ct);

        await tx.CommitAsync(ct);
        return nova;
    }

    /// <summary>Lixeira / "Cancelar este horário": vira Cancelado (nada é apagado). Retorna a nova versão e a situação de antes (para o Desfazer).</summary>
    public static async Task<(int Versao, string StatusAnterior)> CancelarAsync(BancoEconcenter banco, long id, int versao, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        var antes = await Sql.ScalarAsync<string>(con, tx,
            "SELECT status FROM econ.atendimentos WHERE id = @id AND versao_linha = @v FOR UPDATE", ct, ("id", id), ("v", versao))
            ?? throw new ConflitoEdicaoException("atendimentos", id);
        if (antes == StatusAtendimento.Cancelado) throw new RegraNegocioException("Este horário já está cancelado.");
        var nova = (await Sql.ScalarAsync<int?>(con, tx, """
            UPDATE econ.atendimentos SET status = 'cancelado', cancelado_em = now(), cancelado_por = econ.usuario_atual()
             WHERE id = @id RETURNING versao_linha
            """, ct, ("id", id)))!.Value;
        await tx.CommitAsync(ct);
        return (nova, antes);
    }

    /// <summary>Desfazer o cancelamento: volta para a situação de antes.</summary>
    public static async Task<int> DesfazerCancelamentoAsync(BancoEconcenter banco, long id, int versao, string statusAnterior, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        return await Sql.ScalarAsync<int?>(con, null, """
            UPDATE econ.atendimentos SET status = @s, cancelado_em = NULL, cancelado_por = NULL
             WHERE id = @id AND versao_linha = @v AND status = 'cancelado' RETURNING versao_linha
            """, ct, ("s", statusAnterior), ("id", id), ("v", versao)) ?? throw new ConflitoEdicaoException("atendimentos", id);
    }

    /// <summary>
    /// Seletor de status da Agenda (Confirmação / Atendimento): a recepção pode escolher qualquer um à mão.
    /// Retorna a nova versão e o status de antes (para o Desfazer). Cancelado usa <see cref="CancelarAsync"/>.
    /// </summary>
    public static async Task<(int Versao, string Anterior)> MudarStatusAsync(BancoEconcenter banco, long id, int versao, string status,
                                                                            CancellationToken ct = default)
    {
        if (StatusAtendimento.Todos.All(t => t.Valor != status)) throw new RegraNegocioException("Status inválido.");
        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        var antes = await Sql.ScalarAsync<string>(con, tx,
            "SELECT status FROM econ.atendimentos WHERE id = @id AND versao_linha = @v FOR UPDATE", ct, ("id", id), ("v", versao))
            ?? throw new ConflitoEdicaoException("atendimentos", id);
        var nova = (await Sql.ScalarAsync<int?>(con, tx,
            "UPDATE econ.atendimentos SET status = @s WHERE id = @id RETURNING versao_linha", ct, ("s", status), ("id", id)))!.Value;
        await tx.CommitAsync(ct);
        return (nova, antes);
    }

    /// <summary>
    /// Avanço automático (econ.atendimento_avancar): só para a frente, nunca mexe em cancelado/faltou.
    /// A tela de Laudos chama com "atendendo" ao abrir o paciente. Retorna true se mudou.
    /// </summary>
    public static async Task<bool> AvancarAsync(BancoEconcenter banco, long id, string novo, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        return await Sql.ScalarAsync<bool>(con, null, "SELECT econ.atendimento_avancar(@id, @s)", ct, ("id", id), ("s", novo));
    }

    /// <summary>
    /// Desfazer do "Começar atendimento" (clicou sem querer): volta Atendendo → Aguardando e devolve a hora da chegada.
    /// Só funciona enquanto o atendimento ainda está em Atendendo (se um laudo já ficou pronto, não volta).
    /// </summary>
    public static async Task<bool> DesfazerComecarAsync(BancoEconcenter banco, long id, DateTime? chegouEm, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        var n = await Sql.ExecAsync(con, tx, "UPDATE econ.atendimentos SET status = 'aguardando' WHERE id = @id AND ativo AND status = 'atendendo'", ct, ("id", id));
        if (n == 0) { await tx.RollbackAsync(ct); return false; }
        if (chegouEm is { } c)   // o gatilho marcou status_em = agora; devolve a hora em que a pessoa chegou
            await Sql.ExecAsync(con, tx, "UPDATE econ.atendimentos SET status_em = @em WHERE id = @id", ct, ("em", c.ToUniversalTime()), ("id", id));
        await tx.CommitAsync(ct);
        return true;
    }

    /// <summary>"Histórico de alterações" do atendimento, a partir da auditoria (quem fez, quando, o quê).</summary>
    public static async Task<List<ItemHistorico>> HistoricoAsync(BancoEconcenter banco, long id, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT a.em, a.acao, a.antes::text, a.depois::text, u.nome, p.nome
              FROM econ.auditoria a
              LEFT JOIN econ.usuarios u ON u.id = a.usuario_id
              LEFT JOIN econ.perfis p ON p.id = u.perfil_id
             WHERE a.tabela = 'atendimentos' AND a.registro_id = @id
             ORDER BY a.em, a.id
            """, ("id", id.ToString()));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<ItemHistorico>();
        while (await r.ReadAsync(ct))
        {
            var quando = r.GetDateTime(0).ToLocalTime();
            var quem = r.IsDBNull(4) ? "Sistema" : $"{r.GetString(4)} ({r.GetString(5)})";
            var texto = Descrever(r.GetString(1), r.Texto(2), r.Texto(3));
            if (texto is not null) l.Add(new(quando, $"{quando:dd/MM HH:mm} · {quem} {texto}"));
        }
        return l;
    }

    internal static string? Descrever(string acao, string? antesJson, string? depoisJson)
    {
        using var depois = JsonDocument.Parse(depoisJson ?? "{}");
        using var antes = JsonDocument.Parse(antesJson ?? "{}");
        string? D(JsonDocument d, string k) => d.RootElement.TryGetProperty(k, out var v) && v.ValueKind != JsonValueKind.Null ? v.ToString() : null;
        static string Hora(string? iso) => DateTime.TryParse(iso, null, System.Globalization.DateTimeStyles.RoundtripKind, out var t)
            ? t.ToLocalTime().ToString("dd/MM HH:mm") : iso ?? "";

        if (acao == "INSERT")
            return "marcou" + (D(depois, "urgencia") == "true" ? " como urgência" : "") + $" para {Hora(D(depois, "data_hora"))}";
        var partes = new List<string>();
        if (D(depois, "status") is { } st)
            partes.Add(st == StatusAtendimento.Cancelado ? "cancelou"
                       : D(antes, "status") == StatusAtendimento.Cancelado ? "desfez o cancelamento"
                       : $"mudou o status para {StatusAtendimento.Rotulo(st)}" + (D(depois, "status_automatico") == "true" ? " (automático)" : ""));
        if (D(depois, "data_hora") is { } dh) partes.Add($"mudou de {Hora(D(antes, "data_hora"))} para {Hora(dh)}");
        if (D(depois, "urgencia") is { } u) partes.Add(u == "true" ? "marcou como urgência" : "tirou a urgência");
        if (depois.RootElement.EnumerateObject().Any(p => p.Name is "forma_pagamento" or "convenio_id" or "carteirinha" or "senha_autorizacao"))
            partes.Add("alterou o pagamento");
        if (depois.RootElement.TryGetProperty("medico_solicitante_id", out _))
            partes.Add("alterou o médico que encaminhou");
        return partes.Count == 0 ? null : string.Join(", ", partes);
    }

    private static void Validar(MarcacaoEdicao m, bool edicao = false)
    {
        var erro = RegrasAgenda.ValidarMarcacao(m.PacienteNovo && !edicao, m.PacienteId ?? (edicao ? 0 : null), m.NovoNome, m.NovoTelefone,
            m.Exames.Select(e => (e.ExameId, e.Avulso)).ToList(), m.FormaPagamento, m.ConvenioId);
        if (erro is not null) throw new RegraNegocioException(erro);
    }

    private static (string, object?)[] Campos(MarcacaoEdicao m, long pacienteId, string? statusNovo = null) =>
    [
        ("p", pacienteId), ("dh", m.DataHora.Kind == DateTimeKind.Utc ? m.DataHora : DateTime.SpecifyKind(m.DataHora, DateTimeKind.Local).ToUniversalTime()),
        ("u", m.Urgencia),
        ("s", statusNovo ?? m.Status ?? (m.Urgencia && m.DataHora.Date == DateTime.Today ? StatusAtendimento.Aguardando : StatusAtendimento.Agendado)),
        ("m", m.MedicoId), ("f", m.FormaPagamento), ("c", m.FormaPagamento == "convenio" ? m.ConvenioId : null),
        ("cart", m.FormaPagamento == "convenio" ? Sql.Nulo(m.Carteirinha) : null),
        ("senha", m.FormaPagamento == "convenio" ? Sql.Nulo(m.SenhaAutorizacao) : null),
    ];

    private static async Task InserirExameAsync(NpgsqlConnection con, NpgsqlTransaction tx, long atId, short numero, ExameEscolhido e,
                                                MarcacaoEdicao m, CancellationToken ct)
    {
        var exameId = e.ExameId ?? await ExameAvulsoAsync(con, tx, e.Avulso!, ct);
        var valor = await Sql.ScalarAsync<decimal?>(con, tx, """
            SELECT coalesce((SELECT cp.valor FROM econ.convenio_precos cp WHERE cp.ativo AND cp.exame_id = @e AND cp.convenio_id = @c),
                            (SELECT preco_particular FROM econ.exames WHERE id = @e), 0)
            """, ct, ("e", exameId), ("c", m.FormaPagamento == "convenio" ? m.ConvenioId : null)) ?? 0;
        await Sql.ExecAsync(con, tx, """
            INSERT INTO econ.atendimento_exames (atendimento_id, numero, exame_id, exame_avulso_nome, valor)
            VALUES (@a, @n, @e, @av, @v)
            """, ct, ("a", atId), ("n", numero), ("e", exameId), ("av", e.ExameId is null ? e.Avulso!.Trim() : null), ("v", valor));
    }

    /// <summary>"+ Outro exame (digitar)": usa o exame com o mesmo nome se já existir; senão cria um avulso (aparece em Exames para configurar).</summary>
    private static async Task<long> ExameAvulsoAsync(NpgsqlConnection con, NpgsqlTransaction tx, string nome, CancellationToken ct)
    {
        var existente = await Sql.ScalarAsync<long?>(con, tx,
            "SELECT id FROM econ.exames WHERE ativo AND econ.sem_acento(nome) = econ.sem_acento(@n) ORDER BY avulso, id LIMIT 1", ct, ("n", nome.Trim()));
        if (existente is { } id) return id;
        return (await Sql.ScalarAsync<long?>(con, tx,
            "INSERT INTO econ.exames (nome, avulso, preco_particular, duracao_estimada_min) VALUES (@n, true, 0, 20) RETURNING id", ct,
            ("n", char.ToUpper(nome.Trim()[0]) + nome.Trim()[1..])))!.Value;
    }
}

/// <summary>Convênios ativos para o seletor de pagamento (cadastro completo na Fase 5).</summary>
public static class ConveniosRepositorio
{
    public static async Task<List<(long Id, string Nome, bool ExigeSenha)>> AtivosAsync(BancoEconcenter banco, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, "SELECT id, nome, exige_senha FROM econ.convenios WHERE ativo ORDER BY nome");
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<(long, string, bool)>();
        while (await r.ReadAsync(ct)) l.Add((r.GetInt64(0), r.GetString(1), r.GetBoolean(2)));
        return l;
    }
}
