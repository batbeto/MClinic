using System.Text.Json;
using System.Text.Json.Nodes;

namespace Econcenter.Dados.Repositorios;

/// <summary>Uma integração (WhatsApp, nuvem, Drive…): configuração aberta (jsonb) e segredos cifrados (AES-GCM).</summary>
public sealed record Integracao(long? Id, string Tipo, string Provedor, JsonObject Config, JsonObject Segredos, bool Habilitada,
                                DateTime? UltimoTesteEm, bool? UltimoTesteOk, int VersaoLinha)
{
    public string? Texto(string chave) => Config[chave]?.GetValue<string>() is { Length: > 0 } s ? s : null;
    public string? Segredo(string chave) => Segredos[chave]?.GetValue<string>() is { Length: > 0 } s ? s : null;
    public bool Bool(string chave) => Config[chave]?.GetValue<bool>() == true;
}

/// <summary>econ.integracoes: uma linha ativa por tipo. Os tokens nunca vão para a tela, só "guardado".</summary>
public static class IntegracoesRepositorio
{
    public static async Task<Integracao> LerAsync(BancoEconcenter banco, string tipo, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT id, provedor, configuracao::text, segredo_cifrado, habilitada, ultimo_teste_em, ultimo_teste_ok, versao_linha
              FROM econ.integracoes WHERE tipo = @t AND ativo ORDER BY id DESC LIMIT 1
            """, ("t", tipo));
        await using var r = await c.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return new(null, tipo, "", [], [], false, null, null, 0);
        var segredos = new JsonObject();
        if (!r.IsDBNull(3))
            segredos = JsonNode.Parse(banco.Cofre.Decifrar(r.GetFieldValue<byte[]>(3))) as JsonObject ?? [];
        return new(r.GetInt64(0), tipo, r.GetString(1), JsonNode.Parse(r.GetString(2)) as JsonObject ?? [], segredos, r.GetBoolean(4),
                   r.DataHora(5)?.ToLocalTime(), r.IsDBNull(6) ? null : r.GetBoolean(6), r.GetInt32(7));
    }

    /// <summary>
    /// Grava (UPDATE primeiro; INSERT se ainda não existe). Segredo em branco mantém o que já estava guardado.
    /// Retorna a nova versão.
    /// </summary>
    public static async Task<int> SalvarAsync(BancoEconcenter banco, Integracao atual, string provedor, JsonObject config,
                                              IReadOnlyDictionary<string, string?> segredosNovos, bool habilitada, CancellationToken ct = default)
    {
        var segredos = JsonNode.Parse(atual.Segredos.ToJsonString()) as JsonObject ?? [];
        foreach (var (k, v) in segredosNovos)
            if (!string.IsNullOrWhiteSpace(v)) segredos[k] = v.Trim();
        var cifrado = segredos.Count == 0 ? null : banco.Cofre.Cifrar(segredos.ToJsonString());
        await using var con = await banco.AbrirAsync(ct);
        var json = ExamesRepositorio.Json(config.ToJsonString());
        if (atual.Id is { } id)
            return await Sql.ScalarAsync<int?>(con, null, """
                UPDATE econ.integracoes SET provedor = @p, configuracao = @c, segredo_cifrado = @s, habilitada = @h
                 WHERE id = @id AND versao_linha = @v RETURNING versao_linha
                """, ct, ("p", provedor), ("c", json), ("s", cifrado), ("h", habilitada), ("id", id), ("v", atual.VersaoLinha))
                ?? throw new ConflitoEdicaoException("integracoes", id);
        await Sql.ExecAsync(con, null, """
            INSERT INTO econ.integracoes (tipo, provedor, configuracao, segredo_cifrado, habilitada) VALUES (@t, @p, @c, @s, @h)
            """, ct, ("t", atual.Tipo), ("p", provedor), ("c", json), ("s", cifrado), ("h", habilitada));
        return 1;
    }

    /// <summary>Resultado do "Enviar teste" / "Testar conexão" (mostrado como Configurado / com problema).</summary>
    public static async Task RegistrarTesteAsync(BancoEconcenter banco, string tipo, bool ok, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await Sql.ExecAsync(con, null, "UPDATE econ.integracoes SET ultimo_teste_em = now(), ultimo_teste_ok = @ok WHERE tipo = @t AND ativo", ct,
            ("ok", ok), ("t", tipo));
    }

    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web);
}
