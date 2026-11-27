using System.Text;
using System.Text.RegularExpressions;

namespace Econcenter.Core.Laudo;

/// <summary>Texto das linhas do laudo: campos {cN}, normalização e limites (mesma lógica do protótipo Laudo).</summary>
public static partial class TextoLaudo
{
    /// <summary>Campo ainda sem valor aparece assim na prévia e na impressão.</summary>
    public const string Vazio = "____";

    /// <summary>Considerações e linhas digitadas: até 600 caracteres (~6 linhas da folha).</summary>
    public const int LimiteCaracteres = 600;

    /// <summary>Palavra sem espaço maior que isso é quebrada (nada sai da margem).</summary>
    public const int PalavraMaxima = 40;

    /// <summary>Troca {cN} pelo valor; escolha sem valor usa o padrão; o resto vazio vira "____".</summary>
    public static string Preencher(string texto, IReadOnlyList<CampoLaudo> campos, IReadOnlyDictionary<string, string?> valores) =>
        RegexCampo().Replace(texto ?? "", m => Valor(m.Groups[1].Value, campos, valores) ?? Vazio);

    /// <summary>Quantos campos ainda estão sem valor (a tela avisa antes de marcar "pronto").</summary>
    public static int ContarVazios(string texto, IReadOnlyList<CampoLaudo> campos, IReadOnlyDictionary<string, string?> valores) =>
        RegexCampo().Matches(texto ?? "").Count(m => Valor(m.Groups[1].Value, campos, valores) is null);

    private static string? Valor(string chave, IReadOnlyList<CampoLaudo> campos, IReadOnlyDictionary<string, string?> valores)
    {
        if (valores.TryGetValue(chave, out var v) && !string.IsNullOrWhiteSpace(v)) return v.Trim();
        var c = campos.FirstOrDefault(x => x.Chave == chave);
        return c is { Tipo: TipoCampo.Escolha } && !string.IsNullOrWhiteSpace(c.Padrao) ? c.Padrao.Trim() : null;
    }

    /// <summary>Chaves {cN} usadas no texto, na ordem em que aparecem.</summary>
    public static IReadOnlyList<string> ChavesNoTexto(string texto) =>
        RegexCampo().Matches(texto ?? "").Select(m => m.Groups[1].Value).Distinct().ToList();

    /// <summary>
    /// "+ Inserir campo onde está o cursor": usa o próximo cN livre, põe {cN} no cursor e,
    /// para número com unidade, acrescenta a unidade depois se o texto ainda não a tiver ali.
    /// </summary>
    public static (string Texto, CampoLaudo Campo, int Cursor) InserirCampo(string texto, int cursor, CampoLaudo campo,
                                                                             IEnumerable<CampoLaudo>? existentes = null)
    {
        texto ??= "";
        cursor = Math.Clamp(cursor, 0, texto.Length);
        var usadas = ChavesNoTexto(texto).Concat(existentes?.Select(e => e.Chave) ?? []).ToHashSet();
        var n = 1;
        while (usadas.Contains($"c{n}")) n++;
        var chave = $"c{n}";

        var antes = texto[..cursor];
        var depois = texto[cursor..];
        var marca = "{" + chave + "}";
        var sb = new StringBuilder();
        if (antes.Length > 0 && !char.IsWhiteSpace(antes[^1]) && antes[^1] != '(') sb.Append(' ');
        sb.Append(marca);
        var unidade = campo.Unidade?.Trim();
        if (!string.IsNullOrEmpty(unidade) && !depois.TrimStart().StartsWith(unidade, StringComparison.OrdinalIgnoreCase))
            sb.Append(' ').Append(unidade);
        if (depois.Length > 0 && !char.IsWhiteSpace(depois[0]) && !char.IsPunctuation(depois[0])) sb.Append(' ');

        var novo = antes + sb + depois;
        return (novo, campo with { Chave = chave }, antes.Length + sb.Length);
    }

    /// <summary>Tira do jsonb os campos que não aparecem mais no texto (o usuário apagou o {cN}).</summary>
    public static IReadOnlyList<CampoLaudo> CamposUsados(string texto, IEnumerable<CampoLaudo> campos)
    {
        var usadas = ChavesNoTexto(texto).ToHashSet();
        return campos.Where(c => usadas.Contains(c.Chave)).ToList();
    }

    /// <summary>Remove um campo: tira o {cN} (e a unidade logo depois) do texto.</summary>
    public static string TirarCampo(string texto, CampoLaudo campo)
    {
        var padrao = @"\s?\{" + Regex.Escape(campo.Chave) + @"\}" +
                     (string.IsNullOrWhiteSpace(campo.Unidade) ? "" : @"(\s?" + Regex.Escape(campo.Unidade.Trim()) + @"(?![\p{L}\d]))?");
        return Regex.Replace(texto ?? "", padrao, "").Trim();
    }

    /// <summary>
    /// Texto digitado entra no padrão do laudo: espaços sobrando removidos, palavras muito longas
    /// quebradas, primeira letra maiúscula e ponto final se faltar.
    /// </summary>
    public static string Normalizar(string? texto)
    {
        var x = RegexEspacos().Replace(texto ?? "", " ").Trim();
        if (x.Length == 0) return "";
        x = QuebrarPalavrasLongas(x);
        x = char.ToUpper(x[0]) + x[1..];
        if (!".!?:;)".Contains(x[^1])) x += ".";
        return x;
    }

    /// <summary>Espaço a cada 40 caracteres sem espaço (nada sai da margem da folha nem da tela).</summary>
    public static string QuebrarPalavrasLongas(string texto) =>
        RegexPalavraLonga().Replace(texto ?? "", "$1 ");

    /// <summary>"N de 600" para o contador da tela.</summary>
    public static string Contador(string? texto) => $"{(texto ?? "").Length} de {LimiteCaracteres}";

    [GeneratedRegex(@"\{(c\d+)\}")]
    private static partial Regex RegexCampo();

    [GeneratedRegex(@"\s+")]
    private static partial Regex RegexEspacos();

    [GeneratedRegex(@"(\S{40})(?=\S)")]
    private static partial Regex RegexPalavraLonga();
}
