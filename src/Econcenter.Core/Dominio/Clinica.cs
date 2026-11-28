using System.Globalization;
using System.Text.RegularExpressions;

namespace Econcenter.Core.Dominio;

/// <summary>Dados da aba "Clínica e profissional" (linha única econ.clinica).</summary>
public sealed record DadosClinica
{
    /// <summary>Marca genérica até a clínica configurar. Nunca "Econcenter" fixo na tela.</summary>
    public const string NomeGenerico = "Nome da Clínica";
    public const string CorPadrao = "#0F3B3A";

    public string Nome { get; set; } = NomeGenerico;
    public string? Slogan { get; set; }
    public string? RazaoSocial { get; set; }
    public string? Cnpj { get; set; }
    public string? InscricaoMunicipal { get; set; }
    public string? Telefone { get; set; }
    public string? Whatsapp { get; set; }
    public string? Email { get; set; }
    public string? Site { get; set; }
    public string? Cep { get; set; }
    public string? Logradouro { get; set; }
    public string? Numero { get; set; }
    public string? Complemento { get; set; }
    public string? Bairro { get; set; }
    public string? Cidade { get; set; }
    public string? Uf { get; set; }

    public string? ProfissionalNome { get; set; }
    public string? ProfissionalCrm { get; set; }
    public string? ProfissionalUf { get; set; }
    public string? ProfissionalEspecialidade { get; set; }
    public string? ProfissionalRqe { get; set; }
    public string? ProfissionalEmail { get; set; }

    public string CorMenu { get; set; } = CorPadrao;
    public bool CorNoLaudo { get; set; } = true;
    public int VersaoLinha { get; set; }

    /// <summary>Cor dos títulos do laudo: a do menu, se marcado; senão a padrão.</summary>
    public string CorLaudo => CorNoLaudo ? CorMenu : CorPadrao;

    public string Endereco => Juntar(" · ",
        Juntar(", ", Logradouro, Numero), Complemento, Bairro, Juntar("/", Cidade, Uf), Cep);

    public string Contato => Juntar(" · ", Telefone, Whatsapp, string.IsNullOrWhiteSpace(Cnpj) ? null : "CNPJ " + Cnpj);

    /// <summary>Linha do registro na assinatura do laudo. Ex.: "CRM-RN 1234 · Ultrassonografia · RQE 55".</summary>
    public string Registro => Juntar(" · ",
        string.IsNullOrWhiteSpace(ProfissionalCrm) ? null : $"CRM-{ProfissionalUf?.Trim().ToUpperInvariant()} {ProfissionalCrm.Trim()}".Replace("CRM- ", "CRM "),
        ProfissionalEspecialidade,
        string.IsNullOrWhiteSpace(ProfissionalRqe) ? null : "RQE " + ProfissionalRqe.Trim());

    /// <summary>Mensagem para a tela, ou null se puder salvar.</summary>
    public string? Validar()
    {
        if (string.IsNullOrWhiteSpace(Nome)) return "Preencha o nome da clínica.";
        if (!Cores.HexValido(CorMenu)) return "Escolha uma cor válida para o menu.";
        if (!string.IsNullOrWhiteSpace(Uf) && Uf.Trim().Length != 2) return "A UF da clínica tem 2 letras (ex.: RN).";
        if (!string.IsNullOrWhiteSpace(ProfissionalUf) && ProfissionalUf.Trim().Length != 2) return "A UF do CRM tem 2 letras (ex.: RN).";
        if (!string.IsNullOrWhiteSpace(Email) && !Email.Contains('@')) return "Confira o e-mail da clínica.";
        if (!string.IsNullOrWhiteSpace(ProfissionalEmail) && !ProfissionalEmail.Contains('@')) return "Confira o e-mail da profissional.";
        return null;
    }

    internal static string Juntar(string sep, params string?[] partes) =>
        string.Join(sep, partes.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()));
}

/// <summary>Cores do menu (aba Aparência).</summary>
public static partial class Cores
{
    public static readonly (string Hex, string Nome)[] Prontas =
    [
        ("#0F3B3A", "Verde-petróleo (padrão)"),
        ("#1E3A5F", "Azul-marinho"),
        ("#5B1F2E", "Vinho"),
        ("#2B2F33", "Grafite"),
        ("#3D2A5C", "Roxo"),
        ("#1F4D2E", "Verde-floresta"),
    ];

    public static bool HexValido(string? cor) => cor is not null && RegexHex().IsMatch(cor);

    /// <summary>Contraste (WCAG) entre a cor e o texto branco do menu.</summary>
    public static double ContrasteComBranco(string hex)
    {
        if (!HexValido(hex)) return 1;
        double Canal(int i)
        {
            var c = int.Parse(hex.AsSpan(1 + i * 2, 2), NumberStyles.HexNumber) / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        var l = 0.2126 * Canal(0) + 0.7152 * Canal(1) + 0.0722 * Canal(2);
        return 1.05 / (l + 0.05);
    }

    /// <summary>Cor clara demais para o texto branco do menu (contraste abaixo de 4,5:1).</summary>
    public static bool ClaraDemais(string hex) => ContrasteComBranco(hex) < 4.5;

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    private static partial Regex RegexHex();
}

/// <summary>Valores em reais digitados na tela (pt-BR).</summary>
public static class Dinheiro
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Aceita "180", "180,00", "1.234,56" e "R$ 15,5". Recusa negativo e mais de 2 casas.</summary>
    public static bool TentarLer(string? texto, out decimal valor)
    {
        valor = 0;
        if (string.IsNullOrWhiteSpace(texto)) return false;
        var t = texto.Replace("R$", "", StringComparison.OrdinalIgnoreCase).Trim();
        if (!decimal.TryParse(t, NumberStyles.Number, PtBr, out var v) || v < 0 || decimal.Round(v, 2) != v) return false;
        valor = v;
        return true;
    }

    public static string Formatar(decimal valor) => valor.ToString("#,##0.00", PtBr);
}

/// <summary>Textos enviados ao paciente (a integração com o WhatsApp vem na Fase 6).</summary>
public static class MensagensPaciente
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static string Confirmacao(string paciente, string exame, DateTime quando, string clinica, string? preparo) =>
        $"Olá, {PrimeiroNome(paciente)}! Seu exame de {Ou(exame, "[nome do exame]")} está marcado para " +
        $"{quando.ToString("dddd, dd/MM", PtBr)}, às {quando:HH:mm}, na {Ou(clinica, DadosClinica.NomeGenerico)}.\n\n" +
        $"Preparo:\n{Ou(preparo, "Sem preparo.")}\n\n" +
        "Responda 1 para confirmar ou 2 para remarcar.";

    private static string PrimeiroNome(string nome) => nome.Trim().Split(' ', 2)[0];
    private static string Ou(string? v, string padrao) => string.IsNullOrWhiteSpace(v) ? padrao : v.Trim();
}
