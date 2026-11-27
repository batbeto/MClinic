using Econcenter.Core.Dominio;
using Econcenter.Core.Laudo;
using Npgsql;

namespace Econcenter.Dados.Repositorios;

public sealed record EstruturaCatalogo(long Id, string Codigo, string Nome, bool Ativo, int VersaoLinha, int PalavrasChave, int Exames);

/// <summary>Palavra-chave como aparece na lista de uma estrutura.</summary>
public sealed record FraseLista
{
    public long Id { get; init; }
    public int VersaoLinha { get; init; }
    public long EstruturaId { get; init; }
    public string? Grupo { get; init; }
    public string? Rotulo { get; init; }
    public string Texto { get; init; } = "";
    public IReadOnlyList<CampoLaudo> Campos { get; init; } = [];
    public string? ConclusaoSugerida { get; init; }
    public bool Ativo { get; init; } = true;
    /// <summary>Vem de outra estrutura (vínculo): mostra "VINCULADA · vem de X".</summary>
    public bool Vinculada { get; init; }
    public string? Origem { get; init; }
    public long? VinculoId { get; init; }
    public int VinculoVersao { get; init; }
    /// <summary>Outras estruturas onde esta frase também aparece ("TAMBÉM EM X").</summary>
    public IReadOnlyList<string> TambemEm { get; init; } = [];
}

/// <summary>Editor de palavra-chave (nova ou existente).</summary>
public sealed class FraseEdicao
{
    public long? Id { get; set; }
    public int VersaoLinha { get; set; }
    public string? Rotulo { get; set; }
    public string? Grupo { get; set; }
    public string Texto { get; set; } = "";
    public List<CampoLaudo> Campos { get; set; } = [];
    public string? ConclusaoSugerida { get; set; }
}

/// <summary>Tela Exames → "Estruturas e palavras-chave" (catálogo compartilhado entre os exames).</summary>
public static class CatalogoRepositorio
{
    public static async Task<List<EstruturaCatalogo>> ListarAsync(BancoEconcenter banco, bool incluirDesativadas, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT es.id, es.codigo, es.nome, es.ativo, es.versao_linha,
                   (SELECT count(*) FROM econ.vw_frases_da_estrutura v WHERE v.estrutura_id = es.id)::int,
                   (SELECT count(DISTINCT m.exame_id) FROM econ.exame_estruturas s
                      JOIN econ.exame_modelos m ON m.id = s.modelo_id AND m.ativo
                      JOIN econ.exames x ON x.id = m.exame_id AND x.ativo
                     WHERE s.estrutura_id = es.id AND s.ativo)::int
              FROM econ.estruturas es
             WHERE @todas OR es.ativo
             ORDER BY econ.sem_acento(es.nome), es.id
            """, ("todas", incluirDesativadas));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<EstruturaCatalogo>();
        while (await r.ReadAsync(ct))
            l.Add(new(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetBoolean(3), r.GetInt32(4), r.GetInt32(5), r.GetInt32(6)));
        return l;
    }

    /// <summary>Exames que usam a estrutura (para "Usada em N exames: ...").</summary>
    public static async Task<List<string>> UsoAsync(BancoEconcenter banco, long estruturaId, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT DISTINCT x.nome FROM econ.exame_estruturas s
              JOIN econ.exame_modelos m ON m.id = s.modelo_id AND m.ativo
              JOIN econ.exames x ON x.id = m.exame_id AND x.ativo
             WHERE s.estrutura_id = @id AND s.ativo ORDER BY 1
            """, ("id", estruturaId));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<string>();
        while (await r.ReadAsync(ct)) l.Add(r.GetString(0));
        return l;
    }

    public static async Task<long> CriarAsync(BancoEconcenter banco, string nome, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(nome)) throw new RegraNegocioException("Escreva o nome da estrutura.");
        await using var con = await banco.AbrirAsync(ct);
        await GarantirNomeLivreAsync(con, nome, null, ct);
        return (await Sql.ScalarAsync<long?>(con, null, "INSERT INTO econ.estruturas (nome) VALUES (@n) RETURNING id", ct, ("n", nome.Trim())))!.Value;
    }

    /// <summary>Renomear muda em todos os exames que usam a estrutura. Retorna a nova versão.</summary>
    public static async Task<int> RenomearAsync(BancoEconcenter banco, long id, int versao, string nome, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(nome)) throw new RegraNegocioException("Escreva o nome da estrutura.");
        await using var con = await banco.AbrirAsync(ct);
        await GarantirNomeLivreAsync(con, nome, id, ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        var nova = await Sql.ScalarAsync<int?>(con, tx,
            "UPDATE econ.estruturas SET nome = @n WHERE id = @id AND versao_linha = @v RETURNING versao_linha", ct,
            ("n", nome.Trim()), ("id", id), ("v", versao)) ?? throw new ConflitoEdicaoException("estruturas", id);
        await Sql.ExecAsync(con, tx, "UPDATE econ.exame_estruturas SET nome = @n WHERE estrutura_id = @id AND nome IS DISTINCT FROM @n", ct,
            ("n", nome.Trim()), ("id", id));
        await ExamesRepositorio.Notificar(con, tx, "estruturas", id, ct);
        await tx.CommitAsync(ct);
        return nova;
    }

    public static async Task<int> AlternarAtivoAsync(BancoEconcenter banco, EstruturaCatalogo e, bool ativo, CancellationToken ct = default)
    {
        if (ativo)
        {
            await using var con = await banco.AbrirAsync(ct);
            await GarantirNomeLivreAsync(con, e.Nome, e.Id, ct);
        }
        return await Linhas.AlternarAtivoAsync(banco, "estruturas", e.Id, e.VersaoLinha, ativo, ct);
    }

    /// <summary>Palavras-chave da estrutura: próprias (e removidas, se pedir) + vinculadas de outras.</summary>
    public static async Task<List<FraseLista>> FrasesAsync(BancoEconcenter banco, long estruturaId, bool incluirRemovidas, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT f.id, f.versao_linha, f.estrutura_id, f.grupo, f.rotulo, f.texto, f.campos::text, f.conclusao_sugerida, f.ativo,
                   false AS vinculada, NULL::text AS origem, NULL::bigint AS vinc_id, 0 AS vinc_versao, f.ordem AS o,
                   (SELECT array_agg(DISTINCT e2.nome ORDER BY e2.nome) FROM econ.estrutura_frase_vinculos v2
                      JOIN econ.estruturas e2 ON e2.id = v2.estrutura_id
                     WHERE v2.frase_id = f.id AND v2.ativo) AS tambem
              FROM econ.estrutura_frases f
             WHERE f.estrutura_id = @e AND (@todas OR f.ativo)
            UNION ALL
            SELECT f.id, f.versao_linha, f.estrutura_id, f.grupo, f.rotulo, f.texto, f.campos::text, f.conclusao_sugerida, f.ativo,
                   true, eo.nome, v.id, v.versao_linha, 100000 + v.ordem, NULL
              FROM econ.estrutura_frase_vinculos v
              JOIN econ.estrutura_frases f ON f.id = v.frase_id AND f.ativo
              JOIN econ.estruturas eo ON eo.id = f.estrutura_id
             WHERE v.estrutura_id = @e AND v.ativo
             ORDER BY o, id
            """, ("e", estruturaId), ("todas", incluirRemovidas));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<FraseLista>();
        while (await r.ReadAsync(ct))
            l.Add(new FraseLista
            {
                Id = r.GetInt64(0), VersaoLinha = r.GetInt32(1), EstruturaId = r.GetInt64(2), Grupo = r.Texto(3), Rotulo = r.Texto(4),
                Texto = r.GetString(5), Campos = CampoLaudo.LerLista(r.GetString(6)), ConclusaoSugerida = r.Texto(7), Ativo = r.GetBoolean(8),
                Vinculada = r.GetBoolean(9), Origem = r.Texto(10), VinculoId = r.IsDBNull(11) ? null : r.GetInt64(11),
                VinculoVersao = r.GetInt32(12), TambemEm = r.IsDBNull(14) ? [] : r.GetFieldValue<string[]>(14),
            });
        return l;
    }

    /// <summary>Nova palavra-chave ou edição (editar muda em todas as estruturas vinculadas). Retorna o id.</summary>
    public static async Task<long> SalvarFraseAsync(BancoEconcenter banco, long estruturaId, FraseEdicao f, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(f.Texto)) throw new RegraNegocioException("Escreva o texto da palavra-chave.");
        var texto = TextoLaudo.QuebrarPalavrasLongas(f.Texto.Trim());
        var campos = ExamesRepositorio.Json(CampoLaudo.EscreverLista(TextoLaudo.CamposUsados(texto, f.Campos)));
        (string, object?)[] p =
        [
            ("g", Sql.Nulo(f.Grupo)), ("r", Sql.Nulo(f.Rotulo)), ("t", texto), ("c", campos), ("cs", Sql.Nulo(f.ConclusaoSugerida)),
        ];
        await using var con = await banco.AbrirAsync(ct);
        if (f.Id is null)
            return (await Sql.ScalarAsync<long?>(con, null, """
                INSERT INTO econ.estrutura_frases (estrutura_id, grupo, rotulo, texto, campos, conclusao_sugerida, ordem)
                VALUES (@e, @g, @r, @t, @c, @cs, coalesce((SELECT max(ordem) FROM econ.estrutura_frases WHERE estrutura_id = @e), 0) + 1)
                RETURNING id
                """, ct, [.. p, ("e", estruturaId)]))!.Value;
        if (await Sql.ExecAsync(con, null, """
                UPDATE econ.estrutura_frases SET grupo = @g, rotulo = @r, texto = @t, campos = @c, conclusao_sugerida = @cs
                 WHERE id = @id AND versao_linha = @v
                """, ct, [.. p, ("id", f.Id.Value), ("v", f.VersaoLinha)]) == 0)
            throw new ConflitoEdicaoException("estrutura_frases", f.Id.Value);
        return f.Id.Value;
    }

    /// <summary>Remover / Restaurar palavra-chave (= ativo). Laudos antigos não mudam.</summary>
    public static Task<int> AlternarFraseAsync(BancoEconcenter banco, long id, int versao, bool ativo, CancellationToken ct = default) =>
        Linhas.AlternarAtivoAsync(banco, "estrutura_frases", id, versao, ativo, ct);

    /// <summary>Frases de outra estrutura que ainda não estão nesta (para "Vincular de outra estrutura").</summary>
    public static async Task<List<FraseLista>> FrasesParaVincularAsync(BancoEconcenter banco, long deEstruturaId, long paraEstruturaId,
                                                                       string? busca, CancellationToken ct = default)
    {
        var todas = await FrasesAsync(banco, deEstruturaId, incluirRemovidas: false, ct);
        var ja = (await FrasesAsync(banco, paraEstruturaId, false, ct)).Select(f => f.Id).ToHashSet();
        var q = SemAcento(busca);
        return todas.Where(f => !f.Vinculada && !ja.Contains(f.Id) && (q.Length == 0 || SemAcento(f.Rotulo + " " + f.Texto).Contains(q)))
                    .Take(60).ToList();
    }

    /// <summary>Vincular não copia: a frase continua uma só e pertence à estrutura de origem.</summary>
    public static async Task<long> VincularAsync(BancoEconcenter banco, long estruturaId, long fraseId, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        if (await Sql.ScalarAsync<long>(con, null, """
                SELECT count(*) FROM econ.vw_frases_da_estrutura WHERE estrutura_id = @e AND frase_id = @f
                """, ct, ("e", estruturaId), ("f", fraseId)) > 0)
            throw new RegraNegocioException("Esta palavra-chave já está nesta estrutura.");
        return (await Sql.ScalarAsync<long?>(con, null, """
            INSERT INTO econ.estrutura_frase_vinculos (estrutura_id, frase_id, ordem)
            VALUES (@e, @f, coalesce((SELECT max(ordem) FROM econ.estrutura_frase_vinculos WHERE estrutura_id = @e), 0) + 1)
            RETURNING id
            """, ct, ("e", estruturaId), ("f", fraseId)))!.Value;
    }

    /// <summary>Desvincular = ativo false no vínculo (a frase continua na estrutura de origem).</summary>
    public static Task<int> AlternarVinculoAsync(BancoEconcenter banco, long vinculoId, int versao, bool ativo, CancellationToken ct = default) =>
        Linhas.AlternarAtivoAsync(banco, "estrutura_frase_vinculos", vinculoId, versao, ativo, ct);

    private static async Task GarantirNomeLivreAsync(NpgsqlConnection con, string nome, long? exceto, CancellationToken ct)
    {
        if (await Sql.ScalarAsync<long>(con, null,
                "SELECT count(*) FROM econ.estruturas WHERE ativo AND econ.sem_acento(nome) = econ.sem_acento(@n) AND (@x::bigint IS NULL OR id <> @x::bigint)",
                ct, ("n", nome.Trim()), ("x", exceto)) > 0)
            throw new RegraNegocioException($"Já existe a estrutura {nome.Trim()}.");
    }

    internal static string SemAcento(string? s) =>
        new string((s ?? "").Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
            .ToArray()).ToLowerInvariant().Trim();
}

public sealed record ConclusaoModelo(long Id, string Codigo, long? ExameId, string? ExameNome, string Texto, IReadOnlyList<CampoLaudo> Campos,
                                     int Ordem, bool Ativo, int VersaoLinha);

/// <summary>Tela Exames → "Conclusões" (biblioteca da médica).</summary>
public static class ConclusoesRepositorio
{
    /// <param name="exameFiltro">null = todas; 0 com <paramref name="soGerais"/> = só as gerais; senão, as daquele exame.</param>
    public static async Task<List<ConclusaoModelo>> ListarAsync(BancoEconcenter banco, string? busca, bool soGerais, long? exameFiltro,
                                                                bool incluirRemovidas, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT c.id, c.codigo, c.exame_id, x.nome, c.texto, c.campos::text, c.ordem, c.ativo, c.versao_linha
              FROM econ.conclusoes_modelo c
              LEFT JOIN econ.exames x ON x.id = c.exame_id
             WHERE (@todas OR c.ativo)
               AND (NOT @gerais OR c.exame_id IS NULL)
               AND (@exame::bigint IS NULL OR c.exame_id = @exame::bigint)
               AND (@q = '' OR econ.sem_acento(c.texto) LIKE '%' || econ.sem_acento(@q) || '%')
             ORDER BY c.ordem, c.id
            """, ("todas", incluirRemovidas), ("gerais", soGerais), ("exame", exameFiltro), ("q", (busca ?? "").Trim()));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<ConclusaoModelo>();
        while (await r.ReadAsync(ct))
            l.Add(new(r.GetInt64(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetInt64(2), r.Texto(3), r.GetString(4),
                      CampoLaudo.LerLista(r.GetString(5)), r.GetInt32(6), r.GetBoolean(7), r.GetInt32(8)));
        return l;
    }

    public static async Task<int> ContarAtivasAsync(BancoEconcenter banco, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        return (int)await Sql.ScalarAsync<long>(con, null, "SELECT count(*) FROM econ.conclusoes_modelo WHERE ativo", ct);
    }

    /// <summary>
    /// Nova ou edição. Normaliza (maiúscula, ponto final), no máximo 600 caracteres e sem texto repetido.
    /// Editar não muda laudos prontos (eles guardam o texto em laudo_versoes). Retorna o id.
    /// </summary>
    public static async Task<long> SalvarAsync(BancoEconcenter banco, long? id, int versao, string texto, IEnumerable<CampoLaudo> campos,
                                               long? exameId, CancellationToken ct = default)
    {
        var t = TextoLaudo.Normalizar(texto);
        if (t.Length == 0) throw new RegraNegocioException("Escreva o texto da conclusão.");
        if (t.Length > TextoLaudo.LimiteCaracteres) throw new RegraNegocioException($"A conclusão passa de {TextoLaudo.LimiteCaracteres} caracteres. Encurte o texto.");
        var json = ExamesRepositorio.Json(CampoLaudo.EscreverLista(TextoLaudo.CamposUsados(t, campos)));

        await using var con = await banco.AbrirAsync(ct);
        if (await Sql.ScalarAsync<long>(con, null, """
                SELECT count(*) FROM econ.conclusoes_modelo
                 WHERE ativo AND econ.sem_acento(texto) = econ.sem_acento(@t) AND (@id::bigint IS NULL OR id <> @id::bigint)
                """, ct, ("t", t), ("id", id)) > 0)
            throw new RegraNegocioException("Já existe uma conclusão com este mesmo texto.");

        await using var tx = await con.BeginTransactionAsync(ct);
        long resultado;
        if (id is null)
            // Entra no topo da lista (ordem menor que todas)
            resultado = (await Sql.ScalarAsync<long?>(con, tx, """
                INSERT INTO econ.conclusoes_modelo (exame_id, texto, campos, ordem)
                VALUES (@e, @t, @c, coalesce((SELECT min(ordem) FROM econ.conclusoes_modelo), 0) - 1) RETURNING id
                """, ct, ("e", exameId), ("t", t), ("c", json)))!.Value;
        else
        {
            if (await Sql.ExecAsync(con, tx, """
                    UPDATE econ.conclusoes_modelo SET texto = @t, campos = @c, exame_id = @e WHERE id = @id AND versao_linha = @v
                    """, ct, ("t", t), ("c", json), ("e", exameId), ("id", id.Value), ("v", versao)) == 0)
                throw new ConflitoEdicaoException("conclusoes_modelo", id.Value);
            resultado = id.Value;
        }
        await ExamesRepositorio.Notificar(con, tx, "conclusoes_modelo", resultado, ct);
        await tx.CommitAsync(ct);
        return resultado;
    }

    public static Task<int> AlternarAsync(BancoEconcenter banco, long id, int versao, bool ativo, CancellationToken ct = default) =>
        Linhas.AlternarAtivoAsync(banco, "conclusoes_modelo", id, versao, ativo, ct);

    /// <summary>↑ ↓: troca a posição com a vizinha na lista completa (renumera se houver ordem repetida).</summary>
    public static async Task MoverAsync(BancoEconcenter banco, long id, int passo, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        var ids = new List<(long Id, int Ordem)>();
        await using (var c = Sql.Cmd(con, tx, "SELECT id, ordem FROM econ.conclusoes_modelo ORDER BY ordem, id FOR UPDATE"))
        await using (var r = await c.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) ids.Add((r.GetInt64(0), r.GetInt32(1)));
        var i = ids.FindIndex(x => x.Id == id);
        var j = i + passo;
        if (i < 0 || j < 0 || j >= ids.Count) return;

        if (ids.Select(x => x.Ordem).Distinct().Count() != ids.Count)
        {
            for (var k = 0; k < ids.Count; k++)
                if (ids[k].Ordem != k)
                    await Sql.ExecAsync(con, tx, "UPDATE econ.conclusoes_modelo SET ordem = @o WHERE id = @id", ct, ("o", k), ("id", ids[k].Id));
            ids = ids.Select((x, k) => (x.Id, k)).ToList();
        }
        await Sql.ExecAsync(con, tx, "UPDATE econ.conclusoes_modelo SET ordem = @o WHERE id = @id", ct, ("o", ids[j].Ordem), ("id", ids[i].Id));
        await Sql.ExecAsync(con, tx, "UPDATE econ.conclusoes_modelo SET ordem = @o WHERE id = @id", ct, ("o", ids[i].Ordem), ("id", ids[j].Id));
        await tx.CommitAsync(ct);
    }
}
