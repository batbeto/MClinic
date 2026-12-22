using Econcenter.Core.Dominio;
using Econcenter.Dados.Repositorios;

namespace Econcenter.Dados.Entrega;

/// <summary>Atendimento com laudo assinado que ainda não chegou ao paciente.</summary>
public sealed record ItemEntregar(long AtendimentoId, long PacienteId, string Paciente, DateOnly? Nascimento, string Exames, string? Telefone,
                                  bool RecebeWhatsApp, bool Corrigido, int SemAssinar)
{
    /// <summary>Exames assinados: é só o PDF deles que vai.</summary>
    public string Prontos { get; init; } = "";
    /// <summary>Assinatura mais recente que a pessoa viu na lista.</summary>
    public DateTime? AssinadoAte { get; init; }
}

/// <summary>Resultado que já saiu: quando, por quem e como. Os campos da mensagem só vêm no envio por WhatsApp.</summary>
public sealed record ItemEntregue(long AtendimentoId, string Paciente, DateOnly? Nascimento, string Exames, DateTime Em, string Por, string? EmMaos,
                                  string? Telefone, string? Mensagem, string? Situacao, string? Arquivo);

/// <summary>
/// Listas "Para entregar" e "Entregues". A entrega em mãos usa o histórico do laudo (laudo_transicoes, só inclusão):
/// o motivo guarda quem recebeu. O banco exige a permissão ld_enviar para marcar como entregue.
/// </summary>
public static class Entregas
{
    private const string MarcaEmMaos = "Em mãos: ";

    private const string Exames = """
        (SELECT string_agg(coalesce(e.nome, x.exame_avulso_nome), ', ' ORDER BY x.numero)
           FROM econ.atendimento_exames x LEFT JOIN econ.exames e ON e.id = x.exame_id WHERE x.atendimento_id = a.id AND x.ativo)
        """;

    public static async Task<List<ItemEntregar>> ParaEntregarAsync(BancoEconcenter banco, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, $"""
            SELECT a.id, p.id, p.nome, p.data_nascimento, {Exames}, p.telefone, p.whatsapp,
                   bool_or(l.status = 'assinado' AND EXISTS (SELECT 1 FROM econ.laudo_transicoes t WHERE t.laudo_id = l.id AND t.para = 'entregue')),
                   (SELECT count(*) FROM econ.atendimento_exames x
                     WHERE x.atendimento_id = a.id AND x.ativo
                       AND NOT EXISTS (SELECT 1 FROM econ.laudos s WHERE s.atendimento_exame_id = x.id AND s.ativo AND s.status IN ('assinado', 'entregue')))::int,
                   string_agg(coalesce(ev.nome, ae.exame_avulso_nome), ', ' ORDER BY ae.numero) FILTER (WHERE l.status = 'assinado'),
                   max(l.assinado_em) FILTER (WHERE l.status = 'assinado')
              FROM econ.atendimentos a
              JOIN econ.pacientes p ON p.id = a.paciente_id
              JOIN econ.atendimento_exames ae ON ae.atendimento_id = a.id AND ae.ativo
              JOIN econ.laudos l ON l.atendimento_exame_id = ae.id AND l.ativo
              LEFT JOIN econ.exames ev ON ev.id = ae.exame_id
             WHERE a.ativo
             GROUP BY a.id, p.id
            HAVING bool_or(l.status = 'assinado')
             ORDER BY a.data_hora DESC
             LIMIT 200
            """);
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<ItemEntregar>();
        while (await r.ReadAsync(ct))
            l.Add(new(r.GetInt64(0), r.GetInt64(1), r.GetString(2), r.IsDBNull(3) ? null : r.GetFieldValue<DateOnly>(3), r.Texto(4) ?? "",
                      Core.Dominio.WhatsApp.Numero(r.Texto(5)), r.GetBoolean(6), r.GetBoolean(7), r.GetInt32(8))
                  { Prontos = r.Texto(9) ?? "", AssinadoAte = r.IsDBNull(10) ? null : r.GetDateTime(10) });
        return l;
    }

    /// <summary>Entregues nos últimos dias (padrão 60), o mais recente primeiro.</summary>
    public static async Task<List<ItemEntregue>> EntreguesAsync(BancoEconcenter banco, int dias = 60, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, $"""
            SELECT a.id, p.nome, p.data_nascimento, {Exames}, t.em, coalesce(u.nome, 'usuário removido'), t.motivo,
                   m.telefone, m.conteudo, m.status, m.arquivo_nome
              FROM econ.atendimentos a
              JOIN econ.pacientes p ON p.id = a.paciente_id
              JOIN LATERAL (
                    SELECT t.em, t.motivo, t.usuario_id FROM econ.laudo_transicoes t
                      JOIN econ.laudos l ON l.id = t.laudo_id AND l.ativo AND l.status = 'entregue'
                      JOIN econ.atendimento_exames ae ON ae.id = l.atendimento_exame_id AND ae.ativo
                     WHERE ae.atendimento_id = a.id AND t.para = 'entregue'
                     ORDER BY t.id DESC LIMIT 1) t ON true
              LEFT JOIN econ.usuarios u ON u.id = t.usuario_id
              LEFT JOIN LATERAL (
                    SELECT m.telefone, m.conteudo, m.status, m.arquivo_nome FROM econ.mensagens m
                     WHERE m.atendimento_id = a.id AND m.tipo IN ('laudo', 'resultado') AND m.direcao = 'saida' AND m.status <> 'falhou'
                       AND t.motivo IS NULL
                     ORDER BY m.id DESC LIMIT 1) m ON true
             WHERE a.ativo AND t.em > now() - make_interval(days => @d)
               AND NOT EXISTS (SELECT 1 FROM econ.laudos l JOIN econ.atendimento_exames ae ON ae.id = l.atendimento_exame_id AND ae.ativo
                                WHERE ae.atendimento_id = a.id AND l.ativo AND l.status = 'assinado')
             ORDER BY t.em DESC
             LIMIT 200
            """, ("d", dias));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<ItemEntregue>();
        while (await r.ReadAsync(ct))
        {
            var motivo = r.Texto(6);
            l.Add(new(r.GetInt64(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetFieldValue<DateOnly>(2), r.Texto(3) ?? "", r.GetDateTime(4).ToLocalTime(), r.GetString(5),
                      motivo?.StartsWith(MarcaEmMaos) == true ? motivo[MarcaEmMaos.Length..] : null,
                      r.Texto(7), r.Texto(8), r.Texto(9), r.Texto(10)));
        }
        return l;
    }

    /// <summary>Marca como entregues os laudos assinados do atendimento e registra quem recebeu (vazio = o próprio paciente).</summary>
    public static async Task<int> EntregarEmMaosAsync(BancoEconcenter banco, long atendimentoId, long pacienteConferido, string? quemRecebeu,
                                                      DateTime? assinadoAte = null, CancellationToken ct = default)
    {
        var quem = string.IsNullOrWhiteSpace(quemRecebeu) ? "o próprio paciente" : quemRecebeu.Trim();
        if (quem.Length > 80) throw new RegraNegocioException("Use um nome com até 80 letras.");
        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        var ids = new List<long>();
        await using (var c = Sql.Cmd(con, tx, """
            SELECT l.id FROM econ.laudos l
              JOIN econ.atendimento_exames ae ON ae.id = l.atendimento_exame_id AND ae.ativo
              JOIN econ.atendimentos a ON a.id = ae.atendimento_id
             WHERE a.id = @a AND a.paciente_id = @p AND l.ativo AND l.status = 'assinado'
             ORDER BY l.id FOR UPDATE OF l
            """, ("a", atendimentoId), ("p", pacienteConferido)))
        await using (var r = await c.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) ids.Add(r.GetInt64(0));
        if (ids.Count == 0) throw new RegraNegocioException("Este resultado já foi entregue ou o laudo foi reaberto. Atualize a lista.");
        if (assinadoAte is { } visto && await Sql.ScalarAsync<bool>(con, tx, "SELECT EXISTS (SELECT 1 FROM econ.laudos WHERE id = ANY(@ids) AND assinado_em > @v)", ct,
                ("ids", ids.ToArray()), ("v", visto)))
            throw new RegraNegocioException("Um laudo foi assinado depois que você abriu esta lista. Atualize e confira o papel antes de entregar.");
        foreach (var id in ids)
            await LaudoRepositorio.MudarSituacaoAsync(con, tx, id, StatusLaudo.Entregue, MarcaEmMaos + quem, null, ct);
        await tx.CommitAsync(ct);
        return ids.Count;
    }
}
