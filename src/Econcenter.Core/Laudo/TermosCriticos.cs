using System.Text.RegularExpressions;

namespace Econcenter.Core.Laudo;

public enum TipoTermoCritico { Lado, Negacao, Medida }

/// <summary>Trecho do texto que a tela destaca para a médica reler: lado, negação ou número com unidade.</summary>
public sealed record TermoCritico(int Inicio, int Tamanho, TipoTermoCritico Tipo, string Texto);

/// <summary>
/// Acha no texto as palavras em que um erro de ditado ou de frase muda o sentido do laudo:
/// direita/esquerda, sem/com/não, e medidas. É só para destacar; não muda nada.
/// </summary>
public static partial class TermosCriticos
{
    [GeneratedRegex(@"\b(direit[oa]s?|esquerd[oa]s?|bilateral|bilaterais|amb[oa]s|(?-i:[DE])(?![\p{L}\d]))\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RxLado();

    [GeneratedRegex(@"\b(sem|não|nao|nem|ausência|ausencia|ausentes?|nega|negativ[oa]s?|inexistentes?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RxNegacao();

    [GeneratedRegex(@"\b\d+(?:[.,]\d+)*(?:\s*(?:[x×–-]|a)\s*\d+(?:[.,]\d+)*)*\s*(?:cm³|cm3|cm|mm|ml|mL|cc|g|%|bpm|semanas?|dias?)(?![\p{L}\d])",
                    RegexOptions.CultureInvariant)]
    private static partial Regex RxMedida();

    public static IReadOnlyList<TermoCritico> Encontrar(string? texto)
    {
        if (string.IsNullOrEmpty(texto)) return [];
        var achados = new List<TermoCritico>();
        void Juntar(Regex rx, TipoTermoCritico tipo)
        {
            foreach (Match m in rx.Matches(texto)) achados.Add(new(m.Index, m.Length, tipo, m.Value));
        }
        Juntar(RxLado(), TipoTermoCritico.Lado);
        Juntar(RxNegacao(), TipoTermoCritico.Negacao);
        Juntar(RxMedida(), TipoTermoCritico.Medida);
        return [.. achados.OrderBy(a => a.Inicio)];
    }

    /// <summary>O texto em pedaços, marcando números e lado, para a tela destacar (nada é mudado nem perdido).</summary>
    public static IReadOnlyList<(string Texto, bool Destaque)> Trechos(string? texto)
    {
        if (string.IsNullOrEmpty(texto)) return [];
        var partes = new List<(string, bool)>();
        var fim = 0;
        foreach (Match m in RxNumeroOuLado().Matches(texto))
        {
            if (m.Index > fim) partes.Add((texto[fim..m.Index], false));
            partes.Add((m.Value, true));
            fim = m.Index + m.Length;
        }
        if (fim < texto.Length) partes.Add((texto[fim..], false));
        return partes;
    }

    [GeneratedRegex(@"\d+(?:[.,]\d+)*(?:\s*(?:cm³|cm3|cm|mm|ml|mL|cc|g|%|bpm)(?![\p{L}\d]))?|\b(direit[oa]s?|esquerd[oa]s?|bilateral|bilaterais|amb[oa]s|(?-i:[DE])(?![\p{L}\d]))\b",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RxNumeroOuLado();

    /// <summary>Lado citado no texto: "direito", "esquerdo", "ambos" (os dois ou bilateral) ou null.</summary>
    public static string? Lado(string? texto)
    {
        var lados = Encontrar(texto).Where(t => t.Tipo == TipoTermoCritico.Lado).Select(t => t.Texto.ToLowerInvariant()).ToList();
        if (lados.Count == 0) return null;
        var dir = lados.Any(l => l == "d" || l.StartsWith("direit"));
        var esq = lados.Any(l => l == "e" || l.StartsWith("esquerd"));
        if (lados.Any(l => l.StartsWith("bilatera") || l.StartsWith("amb")) || dir && esq) return "ambos";
        return dir ? "direito" : "esquerdo";
    }
}
