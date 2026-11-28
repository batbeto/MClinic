using Econcenter.Core.Dominio;

namespace Econcenter.Dados.Repositorios;

public sealed record MedicoLista(long Id, string Codigo, string Nome, string Situacao, string? Telefone, string? Email, string? Clinica,
                                 int Pacientes, DateTime? Ultimo, bool Ativo, int VersaoLinha, string? Crm = null, string? CrmUf = null);

public sealed class MedicoEdicao
{
    public long? Id { get; set; }
    public int VersaoLinha { get; set; }
    public string Nome { get; set; } = "";
    public string? Telefone { get; set; }
    public string? Email { get; set; }
    public string? Clinica { get; set; }
    public string Situacao { get; set; } = SituacaoMedico.Parceiro;
    /// <summary>CRM e UF (vão na guia SP/SADT do convênio).</summary>
    public string? Crm { get; set; }
    public string? CrmUf { get; set; }
}

/// <summary>Médicos que encaminham pacientes (parceiros e possíveis parceiros).</summary>
public static class MedicosRepositorio
{
    /// <param name="situacao">null = todos; "parceiro" ou "possivel_parceiro".</param>
    public static async Task<List<MedicoLista>> ListarAsync(BancoEconcenter banco, string? busca, string? situacao, bool desativados,
                                                            CancellationToken ct = default)
    {
        var q = (busca ?? "").Trim();
        long? id = Codigos.TentarLer(q, out var pre, out var n) && pre == Codigos.Medico ? n : null;
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT m.id, m.codigo, m.nome, m.situacao, m.telefone, m.email, m.clinica,
                   (SELECT count(DISTINCT a.paciente_id) FROM econ.atendimentos a
                     WHERE a.medico_solicitante_id = m.id AND a.ativo AND a.status <> 'cancelado')::int,
                   (SELECT max(a.data_hora) FROM econ.atendimentos a
                     WHERE a.medico_solicitante_id = m.id AND a.ativo AND a.status <> 'cancelado'),
                   m.ativo, m.versao_linha, m.crm, m.crm_uf
              FROM econ.medicos m
             WHERE m.ativo = NOT @off
               AND (@sit::text IS NULL OR m.situacao = @sit::text)
               AND (@q = '' OR econ.sem_acento(m.nome || ' ' || coalesce(m.clinica, '')) LIKE '%' || econ.sem_acento(@q) || '%'
                    OR m.id = @id::bigint
                    OR (length(econ.so_digitos(@q)) >= 3 AND econ.so_digitos(m.telefone) LIKE '%' || econ.so_digitos(@q) || '%'))
             ORDER BY m.situacao, econ.sem_acento(m.nome)
            """, ("off", desativados), ("sit", situacao), ("q", q), ("id", id));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<MedicoLista>();
        while (await r.ReadAsync(ct))
            l.Add(new(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.Texto(4), r.Texto(5), r.Texto(6), r.GetInt32(7),
                      r.IsDBNull(8) ? null : r.GetDateTime(8).ToLocalTime(), r.GetBoolean(9), r.GetInt32(10), r.Texto(11), r.Texto(12)));
        return l;
    }

    /// <summary>Seletor "Médico que encaminhou" da agenda.</summary>
    public static async Task<List<(long Id, string Nome, string Codigo)>> AtivosAsync(BancoEconcenter banco, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, "SELECT id, nome, codigo FROM econ.medicos WHERE ativo ORDER BY econ.sem_acento(nome)");
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<(long, string, string)>();
        while (await r.ReadAsync(ct)) l.Add((r.GetInt64(0), r.GetString(1), r.GetString(2)));
        return l;
    }

    /// <summary>Novo ou edição. Precisa de nome e de pelo menos um contato (telefone ou e-mail). Retorna o id.</summary>
    public static async Task<long> SalvarAsync(BancoEconcenter banco, MedicoEdicao m, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(m.Nome) || (string.IsNullOrWhiteSpace(m.Telefone) && string.IsNullOrWhiteSpace(m.Email)))
            throw new RegraNegocioException("Preencha pelo menos o nome e um contato.");
        if (!string.IsNullOrWhiteSpace(m.Email) && !m.Email.Contains('@')) throw new RegraNegocioException("Confira o e-mail.");
        if (m.Situacao is not (SituacaoMedico.Parceiro or SituacaoMedico.Possivel)) throw new RegraNegocioException("Escolha a situação.");
        var uf = Sql.Nulo(m.CrmUf) is string u ? u.ToUpperInvariant() : null;
        if (uf is not null && (uf.Length != 2 || !uf.All(char.IsLetter))) throw new RegraNegocioException("A UF do CRM tem 2 letras (ex.: RN).");
        await using var con = await banco.AbrirAsync(ct);
        if (await Sql.ScalarAsync<long>(con, null,
                "SELECT count(*) FROM econ.medicos WHERE ativo AND econ.sem_acento(nome) = econ.sem_acento(@n) AND (@id::bigint IS NULL OR id <> @id::bigint)",
                ct, ("n", m.Nome.Trim()), ("id", m.Id)) > 0)
            throw new RegraNegocioException("Já existe um médico ativo com esse nome.");
        (string, object?)[] p =
        [
            ("n", m.Nome.Trim()), ("t", Sql.Nulo(Pessoas.FormatarTelefone(m.Telefone))), ("e", Sql.Nulo(m.Email)), ("c", Sql.Nulo(m.Clinica)),
            ("s", m.Situacao), ("crm", Sql.Nulo(m.Crm)), ("uf", uf),
        ];
        if (m.Id is null)
            return (await Sql.ScalarAsync<long?>(con, null,
                "INSERT INTO econ.medicos (nome, telefone, email, clinica, situacao, crm, crm_uf) VALUES (@n, @t, @e, @c, @s, @crm, @uf) RETURNING id", ct, p))!.Value;
        if (await Sql.ExecAsync(con, null,
                "UPDATE econ.medicos SET nome = @n, telefone = @t, email = @e, clinica = @c, situacao = @s, crm = @crm, crm_uf = @uf WHERE id = @id AND versao_linha = @v",
                ct, [.. p, ("id", m.Id.Value), ("v", m.VersaoLinha)]) == 0)
            throw new ConflitoEdicaoException("medicos", m.Id.Value);
        return m.Id.Value;
    }

    public static Task<int> AlternarAtivoAsync(BancoEconcenter banco, long id, int versao, bool ativo, CancellationToken ct = default) =>
        Linhas.AlternarAtivoAsync(banco, "medicos", id, versao, ativo, ct);
}
