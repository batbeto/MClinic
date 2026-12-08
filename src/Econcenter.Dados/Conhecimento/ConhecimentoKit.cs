using System.Text.Json.Nodes;

namespace Econcenter.Dados.Conhecimento;

/// <summary>
/// O conhecimento dos laudos no formato que a Marina (docs/marina/kit.js) usa — o mesmo do protótipo (modelos.json, frases.json,
/// conclusoes.json): <c>{ MOD: { exame: [ { modelo, padrao, titulo, tecnica, conclusao, rodape, estruturas: [ { nome, linhas: [[texto,
/// campos, naoImprime]] } ] } ] }, LIB: { estrutura: [[rotulo, texto, campos, conclusao]] }, CONC: [[texto, campos, exame]] }</c>.
/// Sai do mesmo pacote da <see cref="BaseConhecimento"/> (uma leitura só do banco).
/// </summary>
public static class ConhecimentoKit
{
    public static async Task<string> DadosAsync(BancoEconcenter banco, CancellationToken ct = default) =>
        ParaKit(await BaseConhecimento.ExportarAsync(banco, "app", ct));

    /// <summary>Pacote da base de conhecimento → dados da Marina (sem banco; testável).</summary>
    public static string ParaKit(string pacote)
    {
        var raiz = JsonNode.Parse(pacote)!.AsObject();
        var mod = new JsonObject();
        var conc = new JsonArray();
        foreach (var x in Lista(raiz, "exames"))
        {
            var exame = (string)x["nome"]!;
            var modelos = Lista(x, "modelos").ToList();
            if (modelos.Count > 0)
                mod[exame] = new JsonArray([.. modelos.Select(m => (JsonNode)new JsonObject
                {
                    ["modelo"] = (string?)m["nome"] ?? "Padrão", ["padrao"] = (bool?)m["padrao"] ?? false,
                    ["titulo"] = (string?)m["titulo"] ?? "", ["tecnica"] = (string?)m["tecnica"] ?? "",
                    ["conclusao"] = (string?)m["conclusao_normal"] ?? (string?)x["conclusao_normal"] ?? "", ["rodape"] = (string?)m["rodape"] ?? "",
                    ["estruturas"] = new JsonArray([.. Lista(m, "estruturas").Select(e => (JsonNode)new JsonObject
                    {
                        ["nome"] = (string)e["nome"]!,
                        ["linhas"] = new JsonArray([.. Lista(e, "linhas").Select(l => (JsonNode)new JsonArray(
                            (string)l["texto"]!, l["campos"]?.DeepClone() ?? new JsonArray(), !((bool?)l["impressa"] ?? true)))]),
                    })]),
                })]);
            foreach (var c in Lista(x, "conclusoes")) conc.Add(new JsonArray((string)c["texto"]!, c["campos"]?.DeepClone() ?? new JsonArray(), exame));
        }
        foreach (var c in Lista(raiz, "conclusoes_gerais")) conc.Add(new JsonArray((string)c["texto"]!, c["campos"]?.DeepClone() ?? new JsonArray()));

        var lib = new JsonObject();
        foreach (var e in Lista(raiz, "estruturas"))
        {
            var frases = Lista(e, "frases").ToList();
            if (frases.Count == 0) continue;
            lib[(string)e["nome"]!] = new JsonArray([.. frases.Select(f => (JsonNode)new JsonArray(
                (string?)f["rotulo"] ?? "", (string)f["texto"]!, f["campos"]?.DeepClone() ?? new JsonArray(), (string?)f["conclusao"]))]);
        }
        return new JsonObject { ["MOD"] = mod, ["LIB"] = lib, ["CONC"] = conc }.ToJsonString();
    }

    private static IEnumerable<JsonObject> Lista(JsonNode? no, string campo) => (no?[campo] as JsonArray ?? []).OfType<JsonObject>();
}
