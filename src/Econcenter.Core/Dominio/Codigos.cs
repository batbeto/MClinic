using System.Text.RegularExpressions;

namespace Econcenter.Core.Dominio;

/// <summary>
/// Códigos únicos legíveis. O banco gera (coluna "codigo"); esta classe serve
/// para a busca por código na tela e para testes. IDs começam em 0.
/// </summary>
public static partial class Codigos
{
    public const string Paciente = "PAC";
    public const string Exame = "EX";
    public const string Atendimento = "AT";
    public const string Laudo = "LD";
    public const string Medico = "MED";
    public const string Convenio = "CV";
    public const string Guia = "GP";
    public const string Lote = "LT";
    public const string Recebimento = "REC";
    public const string Despesa = "DSP";
    public const string Usuario = "USR";
    public const string NotaFiscal = "NF";
    public const string Imagem = "IMG";
    public const string Perfil = "PRF";
    public const string Estacao = "EST";

    public static string Formatar(string prefixo, long id)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(id);
        return $"{prefixo}-{id:D6}";
    }

    /// <summary>Exame dentro do atendimento: AT-000451-2</summary>
    public static string AtendimentoExame(long atendimentoId, int numero) =>
        $"{Formatar(Atendimento, atendimentoId)}-{numero}";

    /// <summary>Lê "pac-12", "PAC-000012" ou "PAC000012" → (PAC, 12).</summary>
    public static bool TentarLer(string texto, out string prefixo, out long id)
    {
        prefixo = "";
        id = -1;
        var m = RegexCodigo().Match(texto.Trim());
        if (!m.Success) return false;
        prefixo = m.Groups[1].Value.ToUpperInvariant();
        return long.TryParse(m.Groups[2].Value, out id);
    }

    [GeneratedRegex(@"^([A-Za-z]{2,3})-?(\d{1,12})(?:-\d+)?$")]
    private static partial Regex RegexCodigo();
}
