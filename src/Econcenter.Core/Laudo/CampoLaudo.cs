using System.Text.Json;
using System.Text.Json.Nodes;

namespace Econcenter.Core.Laudo;

public enum TipoCampo { Numero, Texto, Escolha }

/// <summary>
/// Campo de valor dentro de uma linha do laudo: no texto aparece como {c1}, {c2}...
/// e a descrição fica na coluna jsonb "campos" (V004):
///   {"chave":"c1","rotulo":"Veia porta","tipo":"numero","unidade":"cm","vn":"até 1,2"}
///   {"chave":"c2","tipo":"escolha","opcoes":["direito","esquerdo"],"padrao":"direito"}
/// </summary>
public sealed record CampoLaudo
{
    public string Chave { get; init; } = "";
    public string? Rotulo { get; init; }
    public TipoCampo Tipo { get; init; } = TipoCampo.Numero;
    public string? Unidade { get; init; }
    public IReadOnlyList<string> Opcoes { get; init; } = [];
    public string? Padrao { get; init; }
    /// <summary>Valor de referência (normalidade), só informativo.</summary>
    public string? Vn { get; init; }

    /// <summary>Igualdade por valor, inclusive das opções (para saber se a linha foi alterada).</summary>
    public bool Equals(CampoLaudo? o) =>
        o is not null && Chave == o.Chave && Rotulo == o.Rotulo && Tipo == o.Tipo && Unidade == o.Unidade
        && Padrao == o.Padrao && Vn == o.Vn && Opcoes.SequenceEqual(o.Opcoes);

    public override int GetHashCode() => HashCode.Combine(Chave, Tipo, Unidade, Padrao, Opcoes.Count);

    public static string TipoParaTexto(TipoCampo t) => t switch
    {
        TipoCampo.Texto => "texto",
        TipoCampo.Escolha => "escolha",
        _ => "numero",
    };

    public static TipoCampo TipoDeTexto(string? t) => t switch
    {
        "texto" => TipoCampo.Texto,
        "escolha" => TipoCampo.Escolha,
        _ => TipoCampo.Numero,
    };

    /// <summary>Lê o jsonb "campos". Texto vazio ou inválido = nenhum campo.</summary>
    public static IReadOnlyList<CampoLaudo> LerLista(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            if (JsonNode.Parse(json) is not JsonArray arr) return [];
            var r = new List<CampoLaudo>();
            foreach (var n in arr.OfType<JsonObject>())
            {
                string? S(string k) => n.TryGetPropertyValue(k, out var v) && v is JsonValue jv && jv.TryGetValue<string>(out var s) ? s : null;
                var chave = S("chave");
                if (string.IsNullOrWhiteSpace(chave)) continue;
                var opcoes = n.TryGetPropertyValue("opcoes", out var o) && o is JsonArray oa
                    ? oa.Select(x => x?.GetValue<string>() ?? "").Where(x => x.Length > 0).ToList()
                    : [];
                r.Add(new CampoLaudo
                {
                    Chave = chave, Rotulo = S("rotulo"), Tipo = TipoDeTexto(S("tipo")), Unidade = S("unidade"),
                    Opcoes = opcoes, Padrao = S("padrao"), Vn = S("vn"),
                });
            }
            return r;
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>Grava a lista no formato do jsonb "campos" (sem as chaves vazias).</summary>
    public static string EscreverLista(IEnumerable<CampoLaudo> campos)
    {
        var arr = new JsonArray();
        foreach (var c in campos)
        {
            var o = new JsonObject { ["chave"] = c.Chave };
            if (!string.IsNullOrWhiteSpace(c.Rotulo)) o["rotulo"] = c.Rotulo;
            o["tipo"] = TipoParaTexto(c.Tipo);
            if (!string.IsNullOrWhiteSpace(c.Unidade)) o["unidade"] = c.Unidade;
            if (c.Opcoes.Count > 0) o["opcoes"] = new JsonArray(c.Opcoes.Select(x => (JsonNode)JsonValue.Create(x)!).ToArray());
            if (!string.IsNullOrWhiteSpace(c.Padrao)) o["padrao"] = c.Padrao;
            if (!string.IsNullOrWhiteSpace(c.Vn)) o["vn"] = c.Vn;
            arr.Add(o);
        }
        return arr.ToJsonString(new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    /// <summary>Como o campo aparece na lista do editor: "Veia porta · número (cm)".</summary>
    public string Descricao => (string.IsNullOrWhiteSpace(Rotulo) ? Chave : Rotulo) + " · " + Tipo switch
    {
        TipoCampo.Numero => "número" + (string.IsNullOrWhiteSpace(Unidade) ? "" : $" ({Unidade})"),
        TipoCampo.Escolha => "escolha: " + string.Join(" / ", Opcoes),
        _ => "texto",
    };

    /// <summary>O que aparece no lugar do {cN} quando a linha é mostrada (não editando).</summary>
    public string Marcador => Tipo switch
    {
        TipoCampo.Escolha => string.Join(" / ", Opcoes),
        _ => string.IsNullOrWhiteSpace(Rotulo) ? (Tipo == TipoCampo.Numero ? "nº" : "texto") : Rotulo,
    };

    /// <summary>
    /// Campo novo a partir do mini-formulário do editor. Escolha precisa de pelo menos 2 opções
    /// (a primeira vira o padrão). Retorna null com a mensagem de erro.
    /// </summary>
    public static CampoLaudo? Novo(string? rotulo, TipoCampo tipo, string? unidade, string? opcoesTexto, out string? erro)
    {
        erro = null;
        var opcoes = tipo == TipoCampo.Escolha ? OpcoesDeTexto(opcoesTexto) : [];
        if (tipo == TipoCampo.Escolha && opcoes.Count < 2)
        {
            erro = "Escreva pelo menos duas opções separadas por ;";
            return null;
        }
        return new CampoLaudo
        {
            Rotulo = string.IsNullOrWhiteSpace(rotulo) ? null : rotulo.Trim(),
            Tipo = tipo,
            Unidade = tipo == TipoCampo.Numero && !string.IsNullOrWhiteSpace(unidade) ? unidade.Trim() : null,
            Opcoes = opcoes,
            Padrao = opcoes.Count > 0 ? opcoes[0] : null,
        };
    }

    /// <summary>"normal; aumentado; diminuído" → lista de opções.</summary>
    public static IReadOnlyList<string> OpcoesDeTexto(string? texto) =>
        (texto ?? "").Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
}
