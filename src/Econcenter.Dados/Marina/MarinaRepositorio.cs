using Econcenter.Core.Dominio;
using Econcenter.Dados.Repositorios;
using Npgsql;
using NpgsqlTypes;

namespace Econcenter.Dados.Marina;

/// <summary>
/// Sugestões, decisões e histórico da Marina (V013). No app o JS só pede; quem decide e grava é aqui.
/// Regras (Esp. funcional e técnica; protótipo docs/marina/kit.js):
/// - Sugestão fica pendente (amarelo) até a Doutora confirmar ou rejeitar. Os botões dela entram direto (<see cref="AplicarDiretoAsync"/>).
/// - Cada decisão numa transação: aplica no laudo (LaudoRepositorio.GravarAsync, trava otimista do laudo), guarda no histórico
///   a foto de antes (linhas e estruturas pelo id) e muda a situação. Versão vista velha → <see cref="ConflitoEdicaoException"/>.
/// - Desfazer volta um passo por vez. Confirmar e rejeitar voltam a sugestão ao amarelo (cópia pendente: decidida não muda);
///   o que veio dos botões só volta o laudo. Nada se apaga: ids estáveis, a foto devolve exatamente o que havia.
/// </summary>
public static class MarinaRepositorio
{
    private const string Colunas = """
        id, codigo, laudo_id, origem, tipo, estrutura, estrutura_id, linha_id, ref_linha_id, ref_estrutura_id, destino, ordem::text,
        alvo_texto, posicao_apos, nova::text, linhas::text, modo, falado, forma, frase_id, texto_novo, situacao, editada, versao_linha
        """;

    // ------------------------------------------------------------------ sugerir · listar · editar

    /// <summary>Grava uma sugestão pendente e o passo "propor" no histórico. Retorna o id.</summary>
    public static async Task<long> ProporAsync(BancoEconcenter banco, PropostaMarina p, QuemPediu quem, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        // O banco também recusa (V014), mas aqui a mensagem já sai pronta para a tela e para a voz.
        var situacao = await Sql.ScalarAsync<string?>(con, tx, "SELECT status FROM econ.laudos WHERE id = @l", ct, ("l", p.LaudoId));
        if (situacao != StatusLaudo.Rascunho)
            throw new RegraNegocioException("O laudo não está em elaboração. Para mudar, reabra o laudo.");
        var id = await InserirAsync(con, tx, p, ct);
        await PassoAsync(con, tx, p.LaudoId, id, "propor", p.Estrutura, Resumo(p), null, quem, ct);
        await tx.CommitAsync(ct);
        return id;
    }

    public static async Task<List<PropostaMarina>> PendentesAsync(BancoEconcenter banco, long laudoId, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        return await ListarAsync(con, null, "laudo_id = @l AND situacao = 'pendente' AND ativo", ct, ("l", laudoId));
    }

    public static async Task<PropostaMarina?> LerAsync(BancoEconcenter banco, long id, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        return (await ListarAsync(con, null, "id = @id", ct, ("id", id))).FirstOrDefault();
    }

    /// <summary>A Doutora mudou o texto da sugestão antes de decidir ("editada"). Retorna a nova versão.</summary>
    public static async Task<int> EditarAsync(BancoEconcenter banco, long id, int versaoVista, LinhaNova nova, QuemPediu quem, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        var r = await Sql.ScalarAsync<int?>(con, tx, """
            UPDATE econ.marina_propostas SET nova = @n, editada = true, texto_novo = true
             WHERE id = @id AND versao_linha = @v AND situacao = 'pendente' RETURNING versao_linha
            """, ct, ("n", Jsonb(nova.ParaJson())), ("id", id), ("v", versaoVista)) ?? throw new ConflitoEdicaoException("marina_propostas", id);
        var p = (await ListarAsync(con, tx, "id = @id", ct, ("id", id)))[0];
        await PassoAsync(con, tx, p.LaudoId, id, "editar", p.Estrutura, nova.Texto, null, quem, ct);
        await tx.CommitAsync(ct);
        return r;
    }

    /// <summary>
    /// Tira uma sugestão ainda pendente sem decidir (a Marina trocou por outra ou a Doutora pediu de novo). Fica como "desfeita"
    /// e o passo vai para o histórico. Versão vista velha ou já decidida → <see cref="ConflitoEdicaoException"/>.
    /// </summary>
    public static async Task RetirarAsync(BancoEconcenter banco, long id, int versaoVista, QuemPediu quem, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        _ = await Sql.ScalarAsync<long?>(con, tx, """
            UPDATE econ.marina_propostas SET situacao = 'desfeita'
             WHERE id = @id AND versao_linha = @v AND situacao = 'pendente' RETURNING id
            """, ct, ("id", id), ("v", versaoVista)) ?? throw new ConflitoEdicaoException("marina_propostas", id);
        var p = (await ListarAsync(con, tx, "id = @id", ct, ("id", id)))[0];
        await PassoAsync(con, tx, p.LaudoId, id, "desfazer", p.Estrutura, "Tirei a sugestão: " + Resumo(p), null, quem, ct);
        await tx.CommitAsync(ct);
    }

    // ------------------------------------------------------------------ decidir

    /// <summary>
    /// Confirma ou rejeita as sugestões (id → versão que a Doutora viu), na ordem em que chegaram.
    /// Tudo ou nada: se uma mudou em outro aparelho, nada é gravado (<see cref="ConflitoEdicaoException"/>).
    /// </summary>
    public static async Task<int> DecidirAsync(BancoEconcenter banco, long laudoId, IReadOnlyDictionary<long, int> vistas, bool confirmar,
                                               QuemPediu quem, CancellationToken ct = default)
    {
        if (vistas.Count == 0) return 0;
        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        var n = await DecidirAsync(con, tx, laudoId, vistas, confirmar, quem, ct);
        await tx.CommitAsync(ct);
        return n;
    }

    private static async Task<int> DecidirAsync(NpgsqlConnection con, NpgsqlTransaction tx, long laudoId, IReadOnlyDictionary<long, int> vistas,
                                                bool confirmar, QuemPediu quem, CancellationToken ct)
    {
        var ps = await ListarAsync(con, tx, "laudo_id = @l AND id = ANY(@ids) FOR UPDATE", ct, ("l", laudoId), ("ids", vistas.Keys.ToArray()));
        foreach (var id in vistas.Keys)
        {
            var p = ps.FirstOrDefault(x => x.Id == id);
            if (p is null || p.Situacao != SituacaoProposta.Pendente || p.VersaoLinha != vistas[id])
                throw new ConflitoEdicaoException("marina_propostas", id);
        }
        LaudoEdicao? l = null;
        if (confirmar)
        {
            l = await LaudoRepositorio.LerAsync(con, laudoId, ct) ?? throw new RegraNegocioException("Laudo não encontrado.");
            if (l.Fechado) throw new RegraNegocioException("Este laudo está pronto. Reabra para corrigir.");
        }
        foreach (var p in ps.OrderBy(x => x.Id))
        {
            string? antes = null;
            if (confirmar)
            {
                antes = await FotoAsync(con, tx, laudoId, ct);
                var mudou = AplicadorMarina.Aplicar(l!, p);
                await LaudoRepositorio.GravarAsync(con, tx, l!, ct);
                if (mudou?.Id is { } eid) await DesmarcarRevisadaAsync(con, tx, eid, ct);
                else if (p.Tipo == TipoProposta.Tirar || p.EstruturaId is not null) await DesmarcarRevisadaAsync(con, tx, p.EstruturaId, ct);
            }
            await Sql.ExecAsync(con, tx, "UPDATE econ.marina_propostas SET situacao = @s WHERE id = @id", ct,
                ("s", confirmar ? SituacaoProposta.Confirmada : SituacaoProposta.Rejeitada), ("id", p.Id));
            await PassoAsync(con, tx, laudoId, p.Id, confirmar ? "confirmar" : "rejeitar", p.Estrutura, Resumo(p), antes, quem, ct);
        }
        return ps.Count;
    }

    /// <summary>Botões da Doutora (+, ✎, ×, ↑ ↓…): propõe e confirma junto, numa transação. Fica no histórico; "desfazer" volta o laudo.</summary>
    public static async Task<long> AplicarDiretoAsync(BancoEconcenter banco, PropostaMarina p, QuemPediu quem, CancellationToken ct = default)
    {
        var doBotao = p with { Forma = "clique" };
        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        var id = await InserirAsync(con, tx, doBotao, ct);
        await PassoAsync(con, tx, p.LaudoId, id, "propor", p.Estrutura, Resumo(doBotao), null, quem, ct);
        var versao = await Sql.ScalarAsync<int>(con, tx, "SELECT versao_linha FROM econ.marina_propostas WHERE id = @id", ct, ("id", id));
        await DecidirAsync(con, tx, p.LaudoId, new Dictionary<long, int> { [id] = versao }, confirmar: true, quem, ct);
        await tx.CommitAsync(ct);
        return id;
    }

    // ------------------------------------------------------------------ desfazer (um passo por vez)

    /// <summary>
    /// Desfaz a última ação do laudo que ainda não foi desfeita: confirmar (volta o laudo; se veio da Marina, a sugestão volta
    /// ao amarelo), rejeitar (a sugestão volta ao amarelo) ou propor (retira a sugestão ainda pendente).
    /// Retorna o que foi desfeito (para a Marina dizer) ou null se não há nada.
    /// </summary>
    public static async Task<string?> DesfazerAsync(BancoEconcenter banco, long laudoId, QuemPediu quem, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        long hid = 0, pid = 0; string acao = "", antes = "";
        await using (var c = Sql.Cmd(con, tx, """
            SELECT h.id, h.acao, h.proposta_id, coalesce(h.antes::text, '')
              FROM econ.marina_historico h JOIN econ.marina_propostas p ON p.id = h.proposta_id
             WHERE h.laudo_id = @l AND h.ativo AND h.acao IN ('confirmar', 'rejeitar', 'propor')
               AND (h.acao <> 'propor' OR p.situacao = 'pendente')
               AND NOT EXISTS (SELECT 1 FROM econ.marina_historico d
                                WHERE d.laudo_id = h.laudo_id AND d.acao = 'desfazer' AND (d.antes ->> 'desfaz')::bigint = h.id)
             ORDER BY h.id DESC LIMIT 1
            """, ("l", laudoId)))
        await using (var r = await c.ExecuteReaderAsync(ct))
        {
            if (!await r.ReadAsync(ct)) return null;
            (hid, acao, pid, antes) = (r.GetInt64(0), r.GetString(1), r.GetInt64(2), r.GetString(3));
        }
        var p = (await ListarAsync(con, tx, "id = @id", ct, ("id", pid)))[0];
        // o histórico guarda o texto inteiro; a fala da Marina fica curta (pedido do Adalberto, 08/12)
        string disse, registro;
        var onde = p.Estrutura ?? "Conclusão";
        switch (acao)
        {
            case "propor":
                await Sql.ExecAsync(con, tx, "UPDATE econ.marina_propostas SET situacao = 'desfeita' WHERE id = @id", ct, ("id", pid));
                (disse, registro) = ($"Tirei a sugestão de {onde}.", "Tirei a sugestão: " + Resumo(p));
                break;
            case "rejeitar":
                await CopiarPendenteAsync(con, tx, pid, ct);
                (disse, registro) = ($"A sugestão de {onde} voltou.", "A sugestão voltou: " + Resumo(p));
                break;
            default:   // confirmar
                await RestaurarFotoAsync(con, tx, laudoId, antes, ct);
                if (!p.DoBotao) await CopiarPendenteAsync(con, tx, pid, ct);
                (disse, registro) = p.DoBotao ? ("Voltei o laudo a como estava.", "Voltei o laudo a como estava.")
                    : ($"Voltei o laudo; {onde} voltou ao amarelo.", "Voltei o laudo e a sugestão ficou em amarelo de novo: " + Resumo(p));
                break;
        }
        await PassoAsync(con, tx, laudoId, pid, "desfazer", p.Estrutura, registro, $$"""{"desfaz": {{hid}}}""", quem, ct);
        await tx.CommitAsync(ct);
        return disse;
    }

    // ------------------------------------------------------------------ revisão · histórico · exame

    /// <summary>
    /// "Marcar como revisada" (não finaliza o exame) ou "desmarcar". Ao marcar, guarda como a estrutura estava (assinatura no
    /// "antes" do histórico): se ela mudar depois, a marca cai — ao decidir sugestões e no <see cref="ConferirRevisadasAsync"/>.
    /// </summary>
    public static async Task RevisarAsync(BancoEconcenter banco, long laudoId, long estruturaId, bool revisada, QuemPediu quem, CancellationToken ct = default) =>
        await RevisarAsync(banco, laudoId, estruturaId, revisada, quem, revisada ? "Marcada como revisada" : "Revisão desmarcada", ct);

    private static async Task RevisarAsync(BancoEconcenter banco, long laudoId, long estruturaId, bool revisada, QuemPediu quem, string texto, CancellationToken ct)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        var nome = await Sql.ScalarAsync<string>(con, tx, """
            UPDATE econ.laudo_estruturas SET revisada_em = CASE WHEN @r THEN now() END, revisada_por = CASE WHEN @r THEN econ.usuario_atual() END
             WHERE id = @e AND laudo_id = @l RETURNING nome
            """, ct, ("r", revisada), ("e", estruturaId), ("l", laudoId)) ?? throw new RegraNegocioException("Estrutura não encontrada neste laudo.");
        string? antes = null;
        if (revisada && (await LaudoRepositorio.LerAsync(con, laudoId, ct))?.Estruturas.FirstOrDefault(e => e.Id == estruturaId) is { } est)
            antes = new System.Text.Json.Nodes.JsonObject { ["estrutura_id"] = estruturaId, ["assinatura"] = TelaMarina.Assinatura(est) }.ToJsonString();
        await PassoAsync(con, tx, laudoId, null, "revisar", nome, texto, antes, quem, ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>
    /// Estruturas marcadas como revisadas que mudaram desde a marca (texto, valores, imprimir ou ordem das linhas) perdem a marca,
    /// com o passo "Revisão desmarcada: a estrutura mudou". A tela chama depois de salvar. Devolve os nomes que perderam a marca.
    /// </summary>
    public static async Task<List<string>> ConferirRevisadasAsync(BancoEconcenter banco, LaudoEdicao l, QuemPediu quem, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(l);
        var caiu = new List<string>();
        var revisadas = await RevisadasAsync(banco, l.Id, ct);
        if (revisadas.Count == 0) return caiu;
        var marcas = new Dictionary<long, string>();
        await using (var con = await banco.AbrirAsync(ct))
        await using (var c = Sql.Cmd(con, """
            SELECT DISTINCT ON ((antes ->> 'estrutura_id')::bigint) (antes ->> 'estrutura_id')::bigint, antes ->> 'assinatura'
              FROM econ.marina_historico
             WHERE laudo_id = @l AND acao = 'revisar' AND antes ->> 'estrutura_id' IS NOT NULL AND ativo
             ORDER BY (antes ->> 'estrutura_id')::bigint, id DESC
            """, ("l", l.Id)))
        await using (var r = await c.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) marcas[r.GetInt64(0)] = r.GetString(1);
        foreach (var (id, nome, _) in revisadas)
        {
            var est = l.Estruturas.FirstOrDefault(e => e.Id == id && !e.Removida);
            if (est is null || !marcas.TryGetValue(id, out var assinatura) || assinatura == TelaMarina.Assinatura(est)) continue;
            await RevisarAsync(banco, l.Id, id, false, quem, "Revisão desmarcada: a estrutura mudou", ct);
            caiu.Add(nome);
        }
        return caiu;
    }

    public static async Task<bool> RevisadaAsync(BancoEconcenter banco, long estruturaId, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        return await Sql.ScalarAsync<bool>(con, null, "SELECT revisada_em IS NOT NULL FROM econ.laudo_estruturas WHERE id = @e", ct, ("e", estruturaId));
    }

    /// <summary>Estruturas marcadas como revisadas neste laudo (id, nome, quando).</summary>
    public static async Task<List<(long Id, string Nome, DateTime Em)>> RevisadasAsync(BancoEconcenter banco, long laudoId, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        var lista = new List<(long, string, DateTime)>();
        await using var c = Sql.Cmd(con, """
            SELECT id, nome, revisada_em FROM econ.laudo_estruturas
             WHERE laudo_id = @l AND revisada_em IS NOT NULL AND NOT removida ORDER BY ordem, id
            """, ("l", laudoId));
        await using var r = await c.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) lista.Add((r.GetInt64(0), r.GetString(1), r.GetDateTime(2)));
        return lista;
    }

    public static async Task<List<PassoMarina>> HistoricoAsync(BancoEconcenter banco, long laudoId, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        var lista = new List<PassoMarina>();
        await using var c = Sql.Cmd(con, """
            SELECT id, acao, proposta_id, estrutura, texto, onde, forma, em FROM econ.marina_historico
             WHERE laudo_id = @l AND ativo ORDER BY id
            """, ("l", laudoId));
        await using var r = await c.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            lista.Add(new PassoMarina(r.GetInt64(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetInt64(2), r.Texto(3), r.Texto(4),
                                      r.GetString(5), r.GetString(6), r.GetDateTime(7)));
        return lista;
    }

    /// <summary>
    /// Histórico do laudo para a tela (Parte 04): quem, quando, PC/celular, voz/clique e o antes/depois da sugestão
    /// (antes = a linha que ela troca ou tira; depois = o texto novo). Mais novo primeiro.
    /// </summary>
    public static async Task<List<PassoDetalhado>> HistoricoDetalhadoAsync(BancoEconcenter banco, long laudoId, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        var lista = new List<PassoDetalhado>();
        await using var c = Sql.Cmd(con, """
            SELECT h.id, h.acao, h.estrutura, h.texto, h.onde, h.forma, h.em, u.nome,
                   p.alvo_texto, p.nova ->> 't', p.tipo, coalesce(p.forma = 'clique', false)
              FROM econ.marina_historico h
              LEFT JOIN econ.usuarios u ON u.id = h.por
              LEFT JOIN econ.marina_propostas p ON p.id = h.proposta_id
             WHERE h.laudo_id = @l AND h.ativo
             ORDER BY h.id DESC
            """, ("l", laudoId));
        await using var r = await c.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            lista.Add(new PassoDetalhado(r.GetInt64(0), r.GetString(1), r.Texto(2), r.Texto(3), r.GetString(4), r.GetString(5), r.GetDateTime(6),
                                         r.Texto(7), r.Texto(8), r.Texto(9), r.Texto(10), r.GetBoolean(11)));
        return lista;
    }

    /// <summary>Registra um passo sem sugestão (finalizar, reabrir, imprimir, fila de impressão).</summary>
    public static async Task RegistrarAsync(BancoEconcenter banco, long laudoId, string acao, string? texto, QuemPediu quem, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await PassoAsync(con, null, laudoId, null, acao, null, texto, null, quem, ct);
    }

    /// <summary>"Confirmar exame": só sem sugestões em amarelo; usa o LaudoRepositorio.MarcarProntoAsync de sempre.</summary>
    public static async Task<int> FinalizarAsync(BancoEconcenter banco, LaudoEdicao l, QuemPediu quem, CancellationToken ct = default)
    {
        var pend = (await PendentesAsync(banco, l.Id, ct)).Count;
        if (pend > 0)
            throw new RegraNegocioException(pend == 1 ? "Decida a sugestão em amarelo antes de confirmar o exame."
                                                      : $"Decida as {pend} sugestões em amarelo antes de confirmar o exame.");
        var v = await LaudoRepositorio.MarcarProntoAsync(banco, l, ct);
        await RegistrarAsync(banco, l.Id, "finalizar", "Exame confirmado", quem, ct);
        return v;
    }

    public static async Task<int> ReabrirAsync(BancoEconcenter banco, LaudoEdicao l, bool podeRetificar, string motivo, QuemPediu quem, CancellationToken ct = default)
    {
        var v = await LaudoRepositorio.ReabrirAsync(banco, l, podeRetificar, motivo, ct);
        await RegistrarAsync(banco, l.Id, "reabrir", "Laudo reaberto: " + motivo.Trim(), quem, ct);
        return v;
    }

    // ------------------------------------------------------------------ apoio

    /// <summary>Frase curta para o histórico e para a Marina dizer.</summary>
    public static string Resumo(PropostaMarina p) => p.Tipo switch
    {
        TipoProposta.Incluir => $"incluir em {p.Estrutura}: {p.Nova?.Texto}",
        TipoProposta.Trocar => $"trocar em {p.Estrutura}: {p.Nova?.Texto}",
        TipoProposta.Tirar => $"tirar de {p.Estrutura}: {p.AlvoTexto}",
        TipoProposta.Normal => $"{p.Estrutura} normal",
        TipoProposta.IncluirEstrutura => $"incluir a estrutura {p.Estrutura}",
        TipoProposta.TirarEstrutura => $"tirar a estrutura {p.Estrutura}",
        TipoProposta.Restaurar => $"{p.Estrutura} volta a como estava",
        TipoProposta.Conclusao => (p.Modo == "acrescentar" ? "acrescentar na conclusão: " : "conclusão: ") + p.Nova?.Texto,
        TipoProposta.Mover => $"mudar de lugar em {p.Estrutura}: {p.AlvoTexto}",
        TipoProposta.TrocarPosicao => $"trocar de lugar em {p.Estrutura}",
        TipoProposta.MoverEstrutura => $"mudar {p.Estrutura} de lugar",
        TipoProposta.TrocarEstruturas => $"trocar estruturas de lugar: {p.Estrutura}",
        TipoProposta.OrdenarEstruturas => "estruturas voltam à ordem de antes",
        _ => p.Tipo,
    };

    private static NpgsqlParameter Jsonb(string? json) => new() { Value = (object?)json ?? DBNull.Value, NpgsqlDbType = NpgsqlDbType.Jsonb };

    private static async Task<long> InserirAsync(NpgsqlConnection con, NpgsqlTransaction tx, PropostaMarina p, CancellationToken ct) =>
        (await Sql.ScalarAsync<long?>(con, tx, """
            INSERT INTO econ.marina_propostas (laudo_id, origem, tipo, estrutura, estrutura_id, linha_id, ref_linha_id, ref_estrutura_id, destino,
                                               ordem, alvo_texto, posicao_apos, nova, linhas, modo, falado, forma, frase_id, texto_novo)
            VALUES (@l, @o, @t, @e, @eid, @lid, @rl, @re, @d, @ord,
                    -- o texto de antes fica guardado (histórico "antes/depois"), mesmo quando a sugestão veio só com o id da linha
                    coalesce(@alvo, (SELECT texto_modelo FROM econ.laudo_linhas WHERE id = @lid)),
                    @pa, @n, @ls, @m, @f, @fo, @fr, @tn) RETURNING id
            """, ct, ("l", p.LaudoId), ("o", p.Origem), ("t", p.Tipo), ("e", Sql.Nulo(p.Estrutura)), ("eid", p.EstruturaId), ("lid", p.LinhaId),
            ("rl", p.RefLinhaId), ("re", p.RefEstruturaId), ("d", p.Destino),
            ("ord", Jsonb(p.Ordem is null ? null : System.Text.Json.JsonSerializer.Serialize(p.Ordem))), ("alvo", p.AlvoTexto),
            ("pa", p.PosicaoApos), ("n", Jsonb(p.Nova?.ParaJson())), ("ls", Jsonb(p.Linhas is null ? null : LinhaNova.ListaParaJson(p.Linhas))),
            ("m", p.Modo), ("f", Sql.Nulo(p.Falado)), ("fo", p.Forma), ("fr", p.FraseId), ("tn", p.TextoNovo)))!.Value;

    private static async Task<List<PropostaMarina>> ListarAsync(NpgsqlConnection con, NpgsqlTransaction? tx, string onde, CancellationToken ct,
                                                                params (string, object?)[] p)
    {
        var lista = new List<PropostaMarina>();
        var porUpdate = onde.EndsWith("FOR UPDATE", StringComparison.Ordinal);
        var filtro = porUpdate ? onde[..^"FOR UPDATE".Length] : onde;
        await using var c = Sql.Cmd(con, tx, $"SELECT {Colunas} FROM econ.marina_propostas WHERE {filtro} ORDER BY id{(porUpdate ? " FOR UPDATE" : "")}", p);
        await using var r = await c.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            lista.Add(new PropostaMarina
            {
                Id = r.GetInt64(0), Codigo = r.GetString(1), LaudoId = r.GetInt64(2), Origem = r.GetString(3), Tipo = r.GetString(4),
                Estrutura = r.Texto(5), EstruturaId = Longo(r, 6), LinhaId = Longo(r, 7), RefLinhaId = Longo(r, 8), RefEstruturaId = Longo(r, 9),
                Destino = r.Texto(10), Ordem = r.IsDBNull(11) ? null : System.Text.Json.JsonSerializer.Deserialize<List<long>>(r.GetString(11)),
                AlvoTexto = r.Texto(12), PosicaoApos = r.Texto(13), Nova = LinhaNova.DeJson(r.Texto(14)), Linhas = LinhaNova.ListaDeJson(r.Texto(15)),
                Modo = r.Texto(16), Falado = r.Texto(17), Forma = r.GetString(18), FraseId = Longo(r, 19), TextoNovo = r.GetBoolean(20),
                Situacao = r.GetString(21), Editada = r.GetBoolean(22), VersaoLinha = r.GetInt32(23),
            });
        return lista;
    }

    private static long? Longo(NpgsqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetInt64(i);

    private static async Task PassoAsync(NpgsqlConnection con, NpgsqlTransaction? tx, long laudoId, long? propostaId, string acao, string? estrutura,
                                         string? texto, string? antes, QuemPediu quem, CancellationToken ct) =>
        await Sql.ExecAsync(con, tx, """
            INSERT INTO econ.marina_historico (laudo_id, proposta_id, acao, estrutura, texto, antes, onde, forma)
            VALUES (@l, @p, @a, @e, @t, @antes, @o, @f)
            """, ct, ("l", laudoId), ("p", propostaId), ("a", acao), ("e", Sql.Nulo(estrutura)), ("t", Sql.Nulo(texto)), ("antes", Jsonb(antes)),
            ("o", quem.Onde), ("f", quem.Forma));

    private static async Task CopiarPendenteAsync(NpgsqlConnection con, NpgsqlTransaction tx, long id, CancellationToken ct) =>
        await Sql.ExecAsync(con, tx, """
            INSERT INTO econ.marina_propostas (laudo_id, origem, celular_id, tipo, estrutura, estrutura_id, linha_id, ref_linha_id, ref_estrutura_id,
                                               destino, ordem, alvo_texto, apos_texto, posicao_apos, restaura_id, nova, linhas, modo, falado, forma,
                                               frase_id, conclusao_id, texto_novo, editada)
            SELECT laudo_id, origem, celular_id, tipo, estrutura, estrutura_id, linha_id, ref_linha_id, ref_estrutura_id,
                   destino, ordem, alvo_texto, apos_texto, posicao_apos, restaura_id, nova, linhas, modo, falado, forma,
                   frase_id, conclusao_id, texto_novo, editada
              FROM econ.marina_propostas WHERE id = @id
            """, ct, ("id", id));

    private static async Task DesmarcarRevisadaAsync(NpgsqlConnection con, NpgsqlTransaction tx, long? estruturaId, CancellationToken ct)
    {
        if (estruturaId is null) return;
        await Sql.ExecAsync(con, tx, "UPDATE econ.laudo_estruturas SET revisada_em = NULL, revisada_por = NULL WHERE id = @e AND revisada_em IS NOT NULL",
            ct, ("e", estruturaId));
    }

    /// <summary>Foto do laudo (conclusão, estruturas e linhas pelo id, inclusive as tiradas) para o "antes" do histórico.</summary>
    private static async Task<string> FotoAsync(NpgsqlConnection con, NpgsqlTransaction tx, long laudoId, CancellationToken ct) =>
        (await Sql.ScalarAsync<string>(con, tx, """
            SELECT jsonb_build_object(
                'conclusao', (SELECT coalesce(impressao_diagnostica, '') FROM econ.laudos WHERE id = @l),
                'estruturas', coalesce((SELECT jsonb_agg(jsonb_build_object('id', id, 'removida', removida, 'ordem', ordem, 'impressa', impressa,
                                                                             'titulo_impresso', titulo_impresso))
                                          FROM econ.laudo_estruturas WHERE laudo_id = @l), '[]'::jsonb),
                'linhas', coalesce((SELECT jsonb_agg(jsonb_build_object('id', id, 'laudo_estrutura_id', laudo_estrutura_id, 'texto_modelo', texto_modelo,
                                                                         'campos', campos, 'valores', valores, 'texto_final', texto_final,
                                                                         'impressa', impressa, 'removida', removida, 'ordem', ordem))
                                      FROM econ.laudo_linhas WHERE laudo_id = @l), '[]'::jsonb))::text
            """, ct, ("l", laudoId)))!;

    /// <summary>Volta o laudo à foto: cada linha e estrutura pelo id; o que nasceu depois fica tirado (nada se apaga).</summary>
    private static async Task RestaurarFotoAsync(NpgsqlConnection con, NpgsqlTransaction tx, long laudoId, string foto, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(foto)) throw new RegraNegocioException("Não há como voltar este passo (sem o antes no histórico).");
        var status = await Sql.ScalarAsync<string>(con, tx, "SELECT status FROM econ.laudos WHERE id = @l FOR UPDATE", ct, ("l", laudoId));
        if (StatusLaudo.Fechado(status ?? "")) throw new RegraNegocioException("Este laudo está pronto. Reabra para corrigir.");
        // um parâmetro do Npgsql só pode estar num comando: cria de novo a cada um
        (string, object?)[] P() => [("l", laudoId), ("f", Jsonb(foto))];
        await Sql.ExecAsync(con, tx, """
            UPDATE econ.laudo_estruturas e SET removida = s.removida, ordem = s.ordem, impressa = s.impressa, titulo_impresso = s.titulo_impresso
              FROM jsonb_to_recordset(@f -> 'estruturas') AS s(id bigint, removida boolean, ordem integer, impressa boolean, titulo_impresso text)
             WHERE e.id = s.id AND e.laudo_id = @l
            """, ct, P());
        await Sql.ExecAsync(con, tx, """
            UPDATE econ.laudo_estruturas SET removida = true
             WHERE laudo_id = @l AND NOT removida AND id NOT IN (SELECT (x ->> 'id')::bigint FROM jsonb_array_elements(@f -> 'estruturas') x)
            """, ct, P());
        await Sql.ExecAsync(con, tx, """
            UPDATE econ.laudo_linhas ll SET laudo_estrutura_id = s.laudo_estrutura_id, texto_modelo = s.texto_modelo, campos = s.campos,
                   valores = s.valores, texto_final = s.texto_final, impressa = s.impressa, removida = s.removida, ordem = s.ordem
              FROM jsonb_to_recordset(@f -> 'linhas') AS s(id bigint, laudo_estrutura_id bigint, texto_modelo text, campos jsonb, valores jsonb,
                                                          texto_final text, impressa boolean, removida boolean, ordem integer)
             WHERE ll.id = s.id AND ll.laudo_id = @l
            """, ct, P());
        await Sql.ExecAsync(con, tx, """
            UPDATE econ.laudo_linhas SET removida = true
             WHERE laudo_id = @l AND NOT removida AND id NOT IN (SELECT (x ->> 'id')::bigint FROM jsonb_array_elements(@f -> 'linhas') x)
            """, ct, P());
        await Sql.ExecAsync(con, tx, "UPDATE econ.laudos SET impressao_diagnostica = nullif(@f ->> 'conclusao', '') WHERE id = @l", ct, P());
    }
}
