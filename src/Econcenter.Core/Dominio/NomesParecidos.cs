using System.Globalization;
using System.Text;

namespace Econcenter.Core.Dominio;

/// <summary>Dois pacientes que podem ser confundidos (mesmo dia, nome parecido) e por quê.</summary>
public sealed record ParDeNomes(long IdA, string NomeA, long IdB, string NomeB, string Motivo);

/// <summary>
/// Pacientes com nome parecido no mesmo dia: a tela destaca os dois e pede a data de nascimento antes de abrir o laudo.
/// Parecido = mesmo nome sem acento/maiúscula/"de, da, do"; ou mesmo primeiro e último nome; ou diferença de até 2 letras.
/// </summary>
public static class NomesParecidos
{
    private static readonly HashSet<string> Ligacoes = ["de", "da", "do", "das", "dos", "e"];

    public static string Normalizar(string? nome)
    {
        if (string.IsNullOrWhiteSpace(nome)) return "";
        var sb = new StringBuilder();
        foreach (var c in nome.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(c));
        return string.Join(' ', sb.ToString().Split([' ', '\t', '.', '-'], StringSplitOptions.RemoveEmptyEntries).Where(p => !Ligacoes.Contains(p)));
    }

    /// <summary>Motivo da confusão possível, ou null se os nomes são bem diferentes.</summary>
    public static string? Motivo(string a, string b)
    {
        var (na, nb) = (Normalizar(a), Normalizar(b));
        if (na.Length == 0 || nb.Length == 0) return null;
        if (na == nb) return "mesmo nome";
        var (pa, pb) = (SemSufixo(na), SemSufixo(nb));
        if (string.Join(' ', pa) == string.Join(' ', pb)) return "mesmo nome, com Júnior/Filho";
        if (pa.Length > 1 && pb.Length > 1 && pa[0] == pb[0] && pa[^1] == pb[^1]) return "mesmo primeiro e último nome";
        if (Math.Min(na.Length, nb.Length) >= 8 && Distancia(na, nb) <= 2) return "nomes quase iguais";
        return null;
    }

    private static readonly HashSet<string> Sufixos = ["junior", "jr", "filho", "filha", "neto", "neta", "sobrinho", "segundo"];

    private static string[] SemSufixo(string normalizado)
    {
        var p = normalizado.Split(' ');
        return p.Length > 1 && Sufixos.Contains(p[^1]) ? p[..^1] : p;
    }

    public static bool Parecidos(string a, string b) => Motivo(a, b) is not null;

    /// <summary>Para cada paciente com nome parecido na lista: os nomes dos outros, com o nascimento, para o aviso na tela.</summary>
    public static IReadOnlyDictionary<long, string> Avisos(IEnumerable<(long Id, string Nome, DateOnly? Nascimento)> pacientes)
    {
        var l = pacientes.DistinctBy(p => p.Id).ToList();
        var avisos = new Dictionary<long, string>();
        foreach (var p in l)
        {
            var outros = l.Where(o => o.Id != p.Id && Parecidos(p.Nome, o.Nome))
                .Select(o => o.Nascimento is { } n ? $"{o.Nome} ({n:dd/MM/yyyy})" : o.Nome).ToList();
            if (outros.Count > 0) avisos[p.Id] = "⚠ Nome parecido: " + string.Join(", ", outros) + ". Confira o nascimento.";
        }
        return avisos;
    }

    /// <summary>Todos os pares parecidos de uma lista (ex.: pacientes do dia). Um paciente não é comparado com ele mesmo.</summary>
    public static IReadOnlyList<ParDeNomes> Pares(IEnumerable<(long Id, string Nome)> pacientes)
    {
        var l = pacientes.DistinctBy(p => p.Id).ToList();
        var pares = new List<ParDeNomes>();
        for (var i = 0; i < l.Count; i++)
            for (var j = i + 1; j < l.Count; j++)
                if (Motivo(l[i].Nome, l[j].Nome) is { } m) pares.Add(new(l[i].Id, l[i].Nome, l[j].Id, l[j].Nome, m));
        return pares;
    }

    private static int Distancia(string a, string b)
    {
        var d = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++) d[j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            var anterior = d[0];
            d[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var guardado = d[j];
                d[j] = Math.Min(Math.Min(d[j] + 1, d[j - 1] + 1), anterior + (a[i - 1] == b[j - 1] ? 0 : 1));
                anterior = guardado;
            }
        }
        return d[b.Length];
    }
}
