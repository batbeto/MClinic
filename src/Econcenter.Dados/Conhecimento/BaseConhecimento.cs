using System.Text.Json;
using System.Text.Json.Nodes;
using Econcenter.Dados.Repositorios;
using Npgsql;
using NpgsqlTypes;

namespace Econcenter.Dados.Conhecimento;

/// <summary>O que uma carga da base de conhecimento fez (o assistente do Implantador mostra).</summary>
public sealed record ResumoConhecimento(int Exames, int Estruturas, int Frases, int Modelos, int ModelosQueJaExistiam, int Conclusoes, int Vinculos)
{
    public int Novos => Exames + Estruturas + Frases + Modelos + Conclusoes + Vinculos;

    public string Texto => Novos == 0
        ? "base de conhecimento conferida: tudo já estava no banco (nada novo)"
        : $"{Exames} exames, {Estruturas} estruturas, {Frases} palavras-chave/frases, {Modelos} modelos de laudo e {Conclusoes} conclusões novos"
          + (ModelosQueJaExistiam > 0 ? $" ({ModelosQueJaExistiam} modelos já existiam e não foram mexidos)" : "");
}

/// <summary>
/// Base de conhecimento dos laudos: exames, estruturas, palavras-chave (frases), modelos de laudo com as linhas e as conclusões.
/// <para>
/// <b>Exportar</b> lê um banco (o de desenvolvimento, já com o que a Dra. ajustou) e gera um pacote JSON.
/// <b>Importar</b> leva o pacote para outro banco (o da clínica, na implantação) <b>só acrescentando o que falta</b>: compara pelo nome
/// (sem acento) e pelo texto, nunca apaga, nunca muda o que já existe; modelo que já existe no exame fica como está.
/// </para>
/// <para>
/// Nunca entra: pacientes, atendimentos, laudos, financeiro, convênios, médicos, usuários, agenda ou configurações da clínica — e dos
/// exames vão só nome, TUSS, duração, preparo e conclusão normal (os preços a clínica cadastra no uso).
/// </para>
/// O pacote embutido (database/conhecimento/base-conhecimento.json) vai dentro da DLL: o Implantador sempre leva a versão certa.
/// </summary>
public static class BaseConhecimento
{
    public const string Formato = "econcenter-base-conhecimento";
    public const int VersaoFormato = 1;
    private const string Recurso = "Conhecimento.base-conhecimento.json";
    private static readonly JsonSerializerOptions Js = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>O pacote que vai junto do Implantador (null se o build não tiver um).</summary>
    public static string? Embutido()
    {
        using var s = typeof(BaseConhecimento).Assembly.GetManifestResourceStream(Recurso);
        if (s is null) return null;
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }

    // ------------------------------------------------------------------ exportar

    public static async Task<string> ExportarAsync(BancoEconcenter banco, string origem, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        return await ExportarAsync(con, origem, ct);
    }

    /// <summary>Lê o conhecimento ativo do banco e devolve o pacote JSON (ordem estável, para dar para comparar versões no git).</summary>
    public static async Task<string> ExportarAsync(NpgsqlConnection con, string origem, CancellationToken ct = default)
    {
        var estruturas = await Ler(con, "SELECT id, nome FROM econ.estruturas WHERE ativo ORDER BY econ.sem_acento(nome), id", r => (Id: r.GetInt64(0), Nome: r.GetString(1)), ct);
        var nomeEst = estruturas.ToDictionary(e => e.Id, e => e.Nome);
        var frases = await Ler(con, """
            SELECT id, estrutura_id, grupo, rotulo, texto, campos::text, conclusao_sugerida, ordem, origem
              FROM econ.estrutura_frases WHERE ativo ORDER BY estrutura_id, ordem, id
            """, r => (Id: r.GetInt64(0), Est: r.GetInt64(1), Grupo: r.Texto(2), Rotulo: r.Texto(3), Texto: r.GetString(4), Campos: r.GetString(5),
                       Conc: r.Texto(6), Ordem: r.GetInt32(7), Origem: r.GetString(8)), ct);
        var fraseRef = frases.ToDictionary(f => f.Id, f => (Estrutura: nomeEst.GetValueOrDefault(f.Est, ""), f.Texto));

        var raiz = new JsonObject
        {
            ["formato"] = Formato, ["versao"] = VersaoFormato, ["gerado_em"] = DateTime.UtcNow.ToString("yyyy-MM-dd"), ["origem"] = origem,
            ["aviso"] = "Só conhecimento dos laudos (exames, estruturas, palavras-chave, modelos, conclusões). Sem pacientes, laudos, financeiro, preços ou usuários.",
        };
        raiz["estruturas"] = new JsonArray([.. estruturas.Select(e => (JsonNode)new JsonObject
        {
            ["nome"] = e.Nome,
            ["frases"] = new JsonArray([.. frases.Where(f => f.Est == e.Id).Select(f => (JsonNode)new JsonObject
            {
                ["grupo"] = f.Grupo, ["rotulo"] = f.Rotulo, ["texto"] = f.Texto, ["campos"] = JsonNode.Parse(f.Campos),
                ["conclusao"] = f.Conc, ["ordem"] = f.Ordem, ["origem"] = f.Origem,
            })]),
        })]);

        var vinculos = await Ler(con, "SELECT estrutura_id, frase_id, ordem FROM econ.estrutura_frase_vinculos WHERE ativo ORDER BY estrutura_id, ordem, id",
                                 r => (Est: r.GetInt64(0), Frase: r.GetInt64(1), Ordem: r.GetInt32(2)), ct);
        raiz["vinculos"] = new JsonArray([.. vinculos.Where(v => nomeEst.ContainsKey(v.Est) && fraseRef.ContainsKey(v.Frase)).Select(v => (JsonNode)new JsonObject
        {
            ["estrutura"] = nomeEst[v.Est], ["frase_estrutura"] = fraseRef[v.Frase].Estrutura, ["frase"] = fraseRef[v.Frase].Texto, ["ordem"] = v.Ordem,
        })]);

        var exames = await Ler(con, """
            SELECT id, nome, codigo_tuss, duracao_estimada_min, preparo, avulso, conclusao_normal FROM econ.exames WHERE ativo ORDER BY econ.sem_acento(nome), id
            """, r => (Id: r.GetInt64(0), Nome: r.GetString(1), Tuss: r.Texto(2), Duracao: (int)r.GetInt16(3), Preparo: r.Texto(4), Avulso: r.GetBoolean(5), Conc: r.Texto(6)), ct);
        var modelos = await Ler(con, """
            SELECT id, exame_id, nome, padrao, titulo_laudo, linha_tecnica, conclusao_normal, rodape, ordem FROM econ.exame_modelos WHERE ativo ORDER BY exame_id, ordem, id
            """, r => (Id: r.GetInt64(0), Exame: r.GetInt64(1), Nome: r.GetString(2), Padrao: r.GetBoolean(3), Titulo: r.Texto(4), Tecnica: r.Texto(5),
                       Conc: r.Texto(6), Rodape: r.Texto(7), Ordem: (int)r.GetInt16(8)), ct);
        var exEst = await Ler(con, """
            SELECT id, exame_id, nome, texto_normal, ordem, modelo_id, estrutura_id, titulo_impresso FROM econ.exame_estruturas WHERE ativo ORDER BY exame_id, ordem, id
            """, r => (Id: r.GetInt64(0), Exame: r.GetInt64(1), Nome: r.GetString(2), Normal: r.GetString(3), Ordem: (int)r.GetInt16(4),
                       Modelo: r.IsDBNull(5) ? (long?)null : r.GetInt64(5), Est: r.IsDBNull(6) ? (long?)null : r.GetInt64(6), Titulo: r.Texto(7)), ct);
        var linhas = await Ler(con, """
            SELECT exame_estrutura_id, frase_id, texto, campos::text, impressa_padrao, revisar, ordem FROM econ.modelo_linhas WHERE ativo ORDER BY exame_estrutura_id, ordem, id
            """, r => (ExEst: r.GetInt64(0), Frase: r.IsDBNull(1) ? (long?)null : r.GetInt64(1), Texto: r.GetString(2), Campos: r.GetString(3),
                       Impressa: r.GetBoolean(4), Revisar: r.GetBoolean(5), Ordem: r.GetInt32(6)), ct);
        var conclusoes = await Ler(con, """
            SELECT exame_id, texto, campos::text, ordem, origem FROM econ.conclusoes_modelo WHERE ativo ORDER BY exame_id NULLS FIRST, ordem, id
            """, r => (Exame: r.IsDBNull(0) ? (long?)null : r.GetInt64(0), Texto: r.GetString(1), Campos: r.GetString(2), Ordem: r.GetInt32(3), Origem: r.GetString(4)), ct);

        JsonObject Estrutura((long Id, long Exame, string Nome, string Normal, int Ordem, long? Modelo, long? Est, string? Titulo) x) => new()
        {
            ["nome"] = x.Nome, ["estrutura"] = x.Est is { } c ? nomeEst.GetValueOrDefault(c) : null, ["texto_normal"] = x.Normal, ["ordem"] = x.Ordem,
            ["titulo_impresso"] = x.Titulo,
            ["linhas"] = new JsonArray([.. linhas.Where(l => l.ExEst == x.Id).Select(l => (JsonNode)new JsonObject
            {
                ["texto"] = l.Texto, ["campos"] = JsonNode.Parse(l.Campos), ["impressa"] = l.Impressa, ["revisar"] = l.Revisar, ["ordem"] = l.Ordem,
                ["frase"] = l.Frase is { } f && fraseRef.TryGetValue(f, out var fr) ? new JsonObject { ["estrutura"] = fr.Estrutura, ["texto"] = fr.Texto } : null,
            })]),
        };
        JsonNode Conclusao((long? Exame, string Texto, string Campos, int Ordem, string Origem) c) =>
            new JsonObject { ["texto"] = c.Texto, ["campos"] = JsonNode.Parse(c.Campos), ["ordem"] = c.Ordem, ["origem"] = c.Origem };

        raiz["exames"] = new JsonArray([.. exames.Select(e => (JsonNode)new JsonObject
        {
            ["nome"] = e.Nome, ["tuss"] = e.Tuss, ["duracao_min"] = e.Duracao, ["preparo"] = e.Preparo, ["avulso"] = e.Avulso, ["conclusao_normal"] = e.Conc,
            ["modelos"] = new JsonArray([.. modelos.Where(m => m.Exame == e.Id).Select(m => (JsonNode)new JsonObject
            {
                ["nome"] = m.Nome, ["padrao"] = m.Padrao, ["titulo"] = m.Titulo, ["tecnica"] = m.Tecnica, ["conclusao_normal"] = m.Conc, ["rodape"] = m.Rodape,
                ["ordem"] = m.Ordem, ["estruturas"] = new JsonArray([.. exEst.Where(x => x.Modelo == m.Id).Select(x => (JsonNode)Estrutura(x))]),
            })]),
            ["estruturas_sem_modelo"] = new JsonArray([.. exEst.Where(x => x.Exame == e.Id && x.Modelo is null).Select(x => (JsonNode)Estrutura(x))]),
            ["conclusoes"] = new JsonArray([.. conclusoes.Where(c => c.Exame == e.Id).Select(Conclusao)]),
        })]);
        raiz["conclusoes_gerais"] = new JsonArray([.. conclusoes.Where(c => c.Exame is null).Select(Conclusao)]);
        return raiz.ToJsonString(Js);
    }

    // ------------------------------------------------------------------ importar

    public static async Task<ResumoConhecimento> ImportarAsync(BancoEconcenter banco, string pacote, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        return await ImportarAsync(con, pacote, ct);
    }

    /// <summary>Acrescenta ao banco o que o pacote tem e o banco não (tudo numa transação). Rodar de novo não duplica nada.</summary>
    public static async Task<ResumoConhecimento> ImportarAsync(NpgsqlConnection con, string pacote, CancellationToken ct = default)
    {
        var raiz = JsonNode.Parse(pacote) as JsonObject ?? throw new InvalidDataException("Pacote da base de conhecimento vazio.");
        if ((string?)raiz["formato"] != Formato) throw new InvalidDataException("Este arquivo não é uma base de conhecimento do Econcenter.");
        if (((int?)raiz["versao"] ?? 0) > VersaoFormato) throw new InvalidDataException("Base de conhecimento de uma versão mais nova: atualize o Implantador.");

        await using var tx = await con.BeginTransactionAsync(ct);
        int nEx = 0, nEst = 0, nFr = 0, nMod = 0, nModJa = 0, nConc = 0, nVinc = 0;

        // estruturas e palavras-chave
        var estrutura = new Dictionary<string, long>(StringComparer.Ordinal);
        async Task<long> EstruturaId(string nome)
        {
            var chave = Chave(nome);
            if (estrutura.TryGetValue(chave, out var id)) return id;
            var achou = await Sql.ScalarAsync<long?>(con, tx, "SELECT id FROM econ.estruturas WHERE ativo AND econ.sem_acento(nome) = econ.sem_acento(@n) ORDER BY id LIMIT 1", ct, ("n", nome.Trim()));
            if (achou is null) { achou = await Sql.ScalarAsync<long?>(con, tx, "INSERT INTO econ.estruturas (nome) VALUES (@n) RETURNING id", ct, ("n", nome.Trim())); nEst++; }
            return estrutura[chave] = achou!.Value;
        }
        async Task<long> FraseId(long est, JsonObject f)
        {
            var texto = (string)f["texto"]!;
            var achou = await Sql.ScalarAsync<long?>(con, tx, "SELECT id FROM econ.estrutura_frases WHERE ativo AND estrutura_id = @e AND texto = @t ORDER BY id LIMIT 1", ct,
                ("e", est), ("t", texto));
            if (achou is not null) return achou.Value;
            nFr++;
            return (await Sql.ScalarAsync<long?>(con, tx, """
                INSERT INTO econ.estrutura_frases (estrutura_id, grupo, rotulo, texto, campos, conclusao_sugerida, ordem, origem)
                VALUES (@e, @g, @r, @t, @c, @cs, @o, @or) RETURNING id
                """, ct, ("e", est), ("g", Sql.Nulo((string?)f["grupo"])), ("r", Sql.Nulo((string?)f["rotulo"])), ("t", texto), ("c", Jsonb(f["campos"])),
                ("cs", Sql.Nulo((string?)f["conclusao"])), ("o", (int?)f["ordem"] ?? 0), ("or", Origem(f))))!.Value;
        }
        async Task<long?> FraseRef(JsonNode? r)
        {
            if (r is not JsonObject o || (string?)o["estrutura"] is not { Length: > 0 } en || (string?)o["texto"] is not { } t) return null;
            return await FraseId(await EstruturaId(en), new JsonObject { ["texto"] = t });
        }

        foreach (var e in Lista(raiz, "estruturas"))
        {
            var id = await EstruturaId((string)e["nome"]!);
            foreach (var f in Lista(e, "frases")) await FraseId(id, f);
        }

        // exames, modelos (com estruturas e linhas) e conclusões
        foreach (var x in Lista(raiz, "exames"))
        {
            var nome = ((string)x["nome"]!).Trim();
            var exame = await Sql.ScalarAsync<long?>(con, tx, "SELECT id FROM econ.exames WHERE ativo AND econ.sem_acento(nome) = econ.sem_acento(@n) ORDER BY id LIMIT 1", ct, ("n", nome));
            if (exame is null)
            {
                exame = await Sql.ScalarAsync<long?>(con, tx, """
                    INSERT INTO econ.exames (nome, codigo_tuss, duracao_estimada_min, preparo, avulso, conclusao_normal) VALUES (@n, @t, @d, @p, @a, @c) RETURNING id
                    """, ct, ("n", nome), ("t", Sql.Nulo((string?)x["tuss"])), ("d", (short)((int?)x["duracao_min"] ?? 20)), ("p", Sql.Nulo((string?)x["preparo"])),
                    ("a", (bool?)x["avulso"] ?? false), ("c", Sql.Nulo((string?)x["conclusao_normal"])));
                nEx++;
            }
            foreach (var m in Lista(x, "modelos"))
            {
                var nomeM = ((string?)m["nome"] ?? "Padrão").Trim();
                if (await Sql.ScalarAsync<long?>(con, tx, "SELECT id FROM econ.exame_modelos WHERE ativo AND exame_id = @x AND econ.sem_acento(nome) = econ.sem_acento(@n) LIMIT 1", ct,
                        ("x", exame), ("n", nomeM)) is not null) { nModJa++; continue; }
                var jaTemPadrao = await Sql.ScalarAsync<long?>(con, tx, "SELECT id FROM econ.exame_modelos WHERE ativo AND padrao AND exame_id = @x LIMIT 1", ct, ("x", exame)) is not null;
                var modelo = (await Sql.ScalarAsync<long?>(con, tx, """
                    INSERT INTO econ.exame_modelos (exame_id, nome, padrao, titulo_laudo, linha_tecnica, conclusao_normal, rodape, ordem)
                    VALUES (@x, @n, @p, @t, @lt, @c, @r, @o) RETURNING id
                    """, ct, ("x", exame), ("n", nomeM), ("p", ((bool?)m["padrao"] ?? false) && !jaTemPadrao), ("t", Sql.Nulo((string?)m["titulo"])),
                    ("lt", Sql.Nulo((string?)m["tecnica"])), ("c", Sql.Nulo((string?)m["conclusao_normal"])), ("r", Sql.Nulo((string?)m["rodape"])),
                    ("o", (short)((int?)m["ordem"] ?? 0))))!.Value;
                nMod++;
                foreach (var es in Lista(m, "estruturas")) await EstruturaDoExame(exame!.Value, modelo, es);
            }
            foreach (var es in Lista(x, "estruturas_sem_modelo"))
                if (await Sql.ScalarAsync<long?>(con, tx, "SELECT id FROM econ.exame_estruturas WHERE ativo AND exame_id = @x AND modelo_id IS NULL AND econ.sem_acento(nome) = econ.sem_acento(@n) LIMIT 1",
                        ct, ("x", exame), ("n", ((string)es["nome"]!).Trim())) is null)
                    await EstruturaDoExame(exame!.Value, null, es);
            foreach (var c in Lista(x, "conclusoes")) await Conclusao(exame, c);
        }
        foreach (var c in Lista(raiz, "conclusoes_gerais")) await Conclusao(null, c);

        foreach (var v in Lista(raiz, "vinculos"))
        {
            var est = await EstruturaId((string)v["estrutura"]!);
            var frase = await FraseRef(new JsonObject { ["estrutura"] = (string?)v["frase_estrutura"], ["texto"] = (string?)v["frase"] });
            if (frase is null || await Sql.ScalarAsync<long?>(con, tx, "SELECT id FROM econ.estrutura_frase_vinculos WHERE ativo AND estrutura_id = @e AND frase_id = @f", ct,
                    ("e", est), ("f", frase)) is not null) continue;
            await Sql.ExecAsync(con, tx, "INSERT INTO econ.estrutura_frase_vinculos (estrutura_id, frase_id, ordem) VALUES (@e, @f, @o)", ct,
                ("e", est), ("f", frase), ("o", (int?)v["ordem"] ?? 0));
            nVinc++;
        }

        await tx.CommitAsync(ct);
        return new ResumoConhecimento(nEx, nEst, nFr, nMod, nModJa, nConc, nVinc);

        async Task EstruturaDoExame(long exame, long? modelo, JsonObject es)
        {
            long? cat = (string?)es["estrutura"] is { Length: > 0 } nc ? await EstruturaId(nc) : null;
            var id = (await Sql.ScalarAsync<long?>(con, tx, """
                INSERT INTO econ.exame_estruturas (exame_id, nome, texto_normal, ordem, modelo_id, estrutura_id, titulo_impresso)
                VALUES (@x, @n, @tn, @o, @m, @e, @ti) RETURNING id
                """, ct, ("x", exame), ("n", ((string)es["nome"]!).Trim()), ("tn", (string?)es["texto_normal"] ?? ""), ("o", (short)((int?)es["ordem"] ?? 0)),
                ("m", Big(modelo)), ("e", Big(cat)), ("ti", Sql.Nulo((string?)es["titulo_impresso"]))))!.Value;
            foreach (var l in Lista(es, "linhas"))
                await Sql.ExecAsync(con, tx, """
                    INSERT INTO econ.modelo_linhas (exame_estrutura_id, frase_id, texto, campos, impressa_padrao, revisar, ordem)
                    VALUES (@e, @f, @t, @c, @i, @r, @o)
                    """, ct, ("e", id), ("f", Big(await FraseRef(l["frase"]))), ("t", (string)l["texto"]!), ("c", Jsonb(l["campos"])),
                    ("i", (bool?)l["impressa"] ?? true), ("r", (bool?)l["revisar"] ?? false), ("o", (int?)l["ordem"] ?? 0));
        }

        async Task Conclusao(long? exame, JsonObject c)
        {
            var texto = (string)c["texto"]!;
            if (await Sql.ScalarAsync<long?>(con, tx, "SELECT id FROM econ.conclusoes_modelo WHERE ativo AND exame_id IS NOT DISTINCT FROM @x AND texto = @t LIMIT 1", ct,
                    ("x", Big(exame)), ("t", texto)) is not null) return;
            await Sql.ExecAsync(con, tx, "INSERT INTO econ.conclusoes_modelo (exame_id, texto, campos, ordem, origem) VALUES (@x, @t, @c, @o, @or)", ct,
                ("x", Big(exame)), ("t", texto), ("c", Jsonb(c["campos"])), ("o", (int?)c["ordem"] ?? 0), ("or", Origem(c)));
            nConc++;
        }
    }

    // ------------------------------------------------------------------ apoio

    private static async Task<List<T>> Ler<T>(NpgsqlConnection con, string sql, Func<NpgsqlDataReader, T> ler, CancellationToken ct)
    {
        var lista = new List<T>();
        await using var c = new NpgsqlCommand(sql, con);
        await using var r = await c.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) lista.Add(ler(r));
        return lista;
    }

    private static IEnumerable<JsonObject> Lista(JsonNode? no, string campo) => (no?[campo] as JsonArray ?? []).OfType<JsonObject>();

    private static string Chave(string nome) => CatalogoRepositorio.SemAcento(nome).Trim().ToLowerInvariant();

    private static string Origem(JsonObject o) => (string?)o["origem"] is "arquivo" or "tela" or "marina" ? (string)o["origem"]! : "arquivo";

    private static NpgsqlParameter Big(long? v) => new() { Value = (object?)v ?? DBNull.Value, NpgsqlDbType = NpgsqlDbType.Bigint };

    private static NpgsqlParameter Jsonb(JsonNode? campos) =>
        new() { Value = campos is JsonArray a ? a.ToJsonString() : "[]", NpgsqlDbType = NpgsqlDbType.Jsonb };
}
