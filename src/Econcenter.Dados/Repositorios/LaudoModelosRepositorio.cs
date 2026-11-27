using Econcenter.Core.Laudo;

namespace Econcenter.Dados.Repositorios;

/// <summary>Modelo pronto para abrir um laudo: estruturas e linhas ativas, na ordem.</summary>
public sealed record ModeloParaLaudo(long Id, string Nome, bool Padrao, string? Titulo, string? Tecnica, string? Conclusao, string? Rodape,
                                     IReadOnlyList<EstruturaParaLaudo> Estruturas)
{
    /// <summary>Laudo novo a partir do modelo: linhas opcionais (impressa_padrao = false) vêm desmarcadas.</summary>
    public LaudoParaMontar ParaMontar() => new()
    {
        Titulo = Titulo, Tecnica = Tecnica, Conclusao = Conclusao, Rodape = Rodape,
        Estruturas = Estruturas.Select((e, i) => new EstruturaParaMontar(e.Id, e.Nome, e.TituloImpresso, Ordem: i)).ToList(),
        Linhas = Estruturas.SelectMany(e => e.Linhas.Select((l, i) => new LinhaParaMontar
        {
            EstruturaId = e.Id, Texto = l.Texto, Campos = l.Campos, Impressa = l.ImpressaPadrao, Ordem = i,
        })).ToList(),
    };
}

public sealed record EstruturaParaLaudo(long Id, long? EstruturaId, string Nome, string? TituloImpresso, IReadOnlyList<LinhaParaLaudo> Linhas);

public sealed record LinhaParaLaudo(long Id, long? FraseId, string Texto, IReadOnlyList<CampoLaudo> Campos, bool ImpressaPadrao);

public sealed record FraseParaLaudo(long Id, string? Rotulo, string Texto, IReadOnlyList<CampoLaudo> Campos, string? ConclusaoSugerida, bool Vinculada);

/// <summary>
/// O que a tela de Laudo (Fase 3) lê do que foi salvo em Exames — sempre o estado atual do banco,
/// então tudo o que é salvo em Exames vale na hora no Laudo.
/// </summary>
public static class LaudoModelosRepositorio
{
    /// <summary>Seletor "Modelo do laudo": modelos ativos do exame, padrão primeiro, depois a ordem.</summary>
    public static async Task<List<ModeloResumo>> ModelosDoExameAsync(BancoEconcenter banco, long exameId, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con,
            "SELECT id, nome, padrao FROM econ.exame_modelos WHERE exame_id = @e AND ativo ORDER BY padrao DESC, ordem, id", ("e", exameId));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<ModeloResumo>();
        while (await r.ReadAsync(ct)) l.Add(new(r.GetInt64(0), r.GetString(1), r.GetBoolean(2)));
        return l;
    }

    /// <summary>Modelo completo (estruturas e linhas ativas). Um rascunho cujo modelo foi desativado continua com o que tinha.</summary>
    public static async Task<ModeloParaLaudo?> ModeloAsync(BancoEconcenter banco, long modeloId, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        (long Id, string Nome, bool Padrao, string? Tit, string? Tec, string? Concl, string? Rod)? m = null;
        await using (var c = Sql.Cmd(con, """
            SELECT id, nome, padrao, titulo_laudo, linha_tecnica, conclusao_normal, rodape FROM econ.exame_modelos WHERE id = @id
            """, ("id", modeloId)))
        await using (var r = await c.ExecuteReaderAsync(ct))
            if (await r.ReadAsync(ct)) m = (r.GetInt64(0), r.GetString(1), r.GetBoolean(2), r.Texto(3), r.Texto(4), r.Texto(5), r.Texto(6));
        if (m is not { } mm) return null;

        var linhas = new Dictionary<long, List<LinhaParaLaudo>>();
        await using (var c = Sql.Cmd(con, """
            SELECT l.exame_estrutura_id, l.id, l.frase_id, l.texto, l.campos::text, l.impressa_padrao
              FROM econ.modelo_linhas l JOIN econ.exame_estruturas s ON s.id = l.exame_estrutura_id
             WHERE s.modelo_id = @m AND l.ativo ORDER BY l.ordem, l.id
            """, ("m", modeloId)))
        await using (var r = await c.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
            {
                var s = r.GetInt64(0);
                if (!linhas.TryGetValue(s, out var l)) linhas[s] = l = [];
                l.Add(new(r.GetInt64(1), r.IsDBNull(2) ? null : r.GetInt64(2), r.GetString(3), CampoLaudo.LerLista(r.GetString(4)), r.GetBoolean(5)));
            }

        var estruturas = new List<EstruturaParaLaudo>();
        await using (var c = Sql.Cmd(con, """
            SELECT s.id, s.estrutura_id, coalesce(es.nome, s.nome), s.titulo_impresso
              FROM econ.exame_estruturas s LEFT JOIN econ.estruturas es ON es.id = s.estrutura_id
             WHERE s.modelo_id = @m AND s.ativo ORDER BY s.ordem, s.id
            """, ("m", modeloId)))
        await using (var r = await c.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
                estruturas.Add(new(r.GetInt64(0), r.IsDBNull(1) ? null : r.GetInt64(1), r.GetString(2), r.Texto(3),
                                   linhas.GetValueOrDefault(r.GetInt64(0)) ?? []));

        return new(mm.Id, mm.Nome, mm.Padrao, mm.Tit, mm.Tec, mm.Concl, mm.Rod, estruturas);
    }

    /// <summary>"+ Palavra-chave" no laudo: frases atuais da estrutura (próprias + vinculadas).</summary>
    public static async Task<List<FraseParaLaudo>> FrasesAsync(BancoEconcenter banco, long estruturaId, string? busca, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT f.id, f.rotulo, f.texto, f.campos::text, f.conclusao_sugerida, v.vinculada
              FROM econ.vw_frases_da_estrutura v JOIN econ.estrutura_frases f ON f.id = v.frase_id
             WHERE v.estrutura_id = @e
               AND (@q = '' OR econ.sem_acento(coalesce(f.rotulo, '') || ' ' || f.texto) LIKE '%' || econ.sem_acento(@q) || '%')
             ORDER BY v.ordem, f.id
             LIMIT 80
            """, ("e", estruturaId), ("q", (busca ?? "").Trim()));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<FraseParaLaudo>();
        while (await r.ReadAsync(ct))
            l.Add(new(r.GetInt64(0), r.Texto(1), r.GetString(2), CampoLaudo.LerLista(r.GetString(3)), r.Texto(4), r.GetBoolean(5)));
        return l;
    }

    /// <summary>Busca da conclusão no laudo: as gerais + as daquele exame, na ordem da biblioteca.</summary>
    public static async Task<List<ConclusaoModelo>> ConclusoesAsync(BancoEconcenter banco, long exameId, string? busca, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT c.id, c.codigo, c.exame_id, NULL::text, c.texto, c.campos::text, c.ordem, c.ativo, c.versao_linha
              FROM econ.conclusoes_modelo c
             WHERE c.ativo AND (c.exame_id IS NULL OR c.exame_id = @e)
               AND (@q = '' OR econ.sem_acento(c.texto) LIKE '%' || econ.sem_acento(@q) || '%')
             ORDER BY c.ordem, c.id
             LIMIT 60
            """, ("e", exameId), ("q", (busca ?? "").Trim()));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<ConclusaoModelo>();
        while (await r.ReadAsync(ct))
            l.Add(new(r.GetInt64(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetInt64(2), null, r.GetString(4),
                      CampoLaudo.LerLista(r.GetString(5)), r.GetInt32(6), r.GetBoolean(7), r.GetInt32(8)));
        return l;
    }
}
