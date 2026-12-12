using System.Text.RegularExpressions;

namespace Biblioteca.Base.Dominio;

/// <summary>
/// Códigos únicos legíveis PREFIXO-000000 (o banco gera na coluna "codigo"; IDs começam em 0).
/// A busca aceita o código digitado de vários jeitos: "cli-12", "CLI-000012", "CLI000012".
/// Origem: Econcenter (Codigos), sem a lista fixa de prefixos.
/// </summary>
public static partial class CodigoLegivel
{
    public static string Formatar(string prefixo, long id, int digitos = 6)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(id);
        return $"{prefixo.ToUpperInvariant()}-{id.ToString().PadLeft(digitos, '0')}";
    }

    /// <summary>Item dentro de outro: AT-000451-2.</summary>
    public static string Filho(string prefixo, long paiId, int numero) => $"{Formatar(prefixo, paiId)}-{numero}";

    public static bool TentarLer(string texto, out string prefixo, out long id)
    {
        prefixo = ""; id = -1;
        var m = Regex().Match((texto ?? "").Trim());
        if (!m.Success) return false;
        prefixo = m.Groups[1].Value.ToUpperInvariant();
        return long.TryParse(m.Groups[2].Value, out id);
    }

    /// <summary>Como <see cref="TentarLer"/>, mas só aceita o prefixo esperado.</summary>
    public static long? LerId(string texto, string prefixoEsperado) =>
        TentarLer(texto, out var p, out var id) && p == prefixoEsperado.ToUpperInvariant() ? id : null;

    [GeneratedRegex(@"^([A-Za-z]{2,4})-?(\d{1,12})(?:-\d+)?$")]
    private static partial Regex Regex();
}
