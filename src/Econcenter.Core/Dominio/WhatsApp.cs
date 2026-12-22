using System.Globalization;
using System.Text.RegularExpressions;

namespace Econcenter.Core.Dominio;

/// <summary>Regras do WhatsApp que não dependem do banco nem do provedor.</summary>
public static partial class WhatsApp
{
    public const string Uazapi = "uazapi";
    public const string Zapi = "zapi";
    public const string Meta = "meta";

    public static readonly (string Valor, string Rotulo)[] Provedores =
        [(Uazapi, "UAZAPI"), (Zapi, "Z-API"), (Meta, "API oficial (Meta)")];

    /// <summary>
    /// Número no formato internacional só com dígitos (5584999990000). Aceita (84) 9 9999-0000, 84999990000, +55 84…
    /// Retorna null se não parecer um celular/telefone brasileiro.
    /// </summary>
    public static string? Numero(string? telefone)
    {
        var d = new string((telefone ?? "").Where(char.IsDigit).ToArray());
        if (d.StartsWith('0')) d = d.TrimStart('0');
        if (d.Length is 10 or 11) return "55" + d;
        if (d.StartsWith("55") && d.Length is 12 or 13) return d;
        return null;
    }

    /// <summary>5584999990000 → (84) 9 9999-0000 (para mostrar na tela).</summary>
    public static string Mostrar(string? numero)
    {
        if (string.IsNullOrEmpty(numero)) return "";
        var d = numero.StartsWith("55") && numero.Length >= 12 ? numero[2..] : numero;
        return Pessoas.FormatarTelefone(d);
    }

    /// <summary>Resposta do paciente à confirmação/lembrete: "1" confirma, "2" quer remarcar.</summary>
    public static RespostaPaciente? Interpretar(string? texto)
    {
        var t = (texto ?? "").Trim().TrimEnd('.', '!').Trim().ToLowerInvariant();
        return t switch
        {
            "1" or "1️⃣" or "sim" or "confirmo" or "confirmado" or "ok" => RespostaPaciente.Confirmar,
            "2" or "2️⃣" or "remarcar" or "quero remarcar" => RespostaPaciente.Remarcar,
            _ => null,
        };
    }
}

public enum RespostaPaciente { Confirmar, Remarcar }

/// <summary>Eventos que disparam mensagem sozinha (cada um ligado a uma mensagem padronizada).</summary>
public static class MensagemAutomatica
{
    public const string Confirmacao = "confirmacao";
    public const string Lembrete = "lembrete";
    public const string Resultado = "resultado";
    public const string Falta = "falta";

    public static readonly (string Valor, string Titulo, string Descricao)[] Todas =
    [
        (Confirmacao, "Confirmação ao marcar", "Dia, hora, endereço e o preparo do exame, logo depois de marcar."),
        (Lembrete, "Lembrete na véspera", "Com as opções 1 para confirmar e 2 para remarcar."),
        (Resultado, "Resultado pronto", "Texto usado quando alguém confere e envia o resultado. Não sai sozinho."),
        (Falta, "Paciente faltou", "Oferece um novo horário."),
    ];

    public static string Titulo(string? v) => Todas.FirstOrDefault(t => t.Valor == v).Titulo ?? "";
}

/// <summary>Um campo {cN} de uma mensagem padronizada, com o rótulo mostrado na hora de enviar.</summary>
public sealed record CampoMensagem(string Chave, string Rotulo);

/// <summary>
/// Texto das mensagens padronizadas: variáveis automáticas ({paciente}, {data}, {hora}, {exames}, {preparo},
/// {clinica}, {endereco}, {link}…) vêm do atendimento; os campos {c1}, {c2}… são digitados na hora de enviar.
/// </summary>
public static partial class TextoMensagem
{
    public static readonly (string Chave, string Descricao)[] Variaveis =
    [
        ("paciente", "primeiro nome do paciente"), ("nome_completo", "nome completo"), ("data", "data do exame (27/11/2026)"),
        ("dia_semana", "dia da semana (sexta-feira)"), ("hora", "hora (14:20)"), ("exames", "exames marcados"),
        ("preparo", "preparo dos exames (cadastro de exames)"), ("clinica", "nome da clínica"), ("endereco", "endereço da clínica"),
        ("telefone_clinica", "telefone da clínica"), ("link", "link do resultado"), ("codigo", "código de acesso do link"), ("validade", "validade do link"),
        ("atendimento", "código do atendimento"),
    ];

    [GeneratedRegex(@"\{(c\d{1,2}|[a-z_]+)\}")]
    private static partial Regex Marcador();

    [GeneratedRegex(@"\{c(\d{1,2})\}")]
    private static partial Regex Campo();

    /// <summary>Campos {cN} do texto, em ordem (c1, c2, c10…), sem repetir.</summary>
    public static List<string> Campos(string? texto) =>
        Campo().Matches(texto ?? "").Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).Distinct().Order()
               .Select(n => $"c{n}").ToList();

    /// <summary>Marcadores na ordem em que aparecem (para os parâmetros do modelo da Meta).</summary>
    public static List<string> Marcadores(string? texto) => Marcador().Matches(texto ?? "").Select(m => m.Groups[1].Value).ToList();

    /// <summary>Variáveis {x} que não existem (erro de digitação no cadastro).</summary>
    public static List<string> Desconhecidas(string? texto) =>
        Marcadores(texto).Where(k => !k.StartsWith('c') || !Campo().IsMatch("{" + k + "}"))
                         .Where(k => Variaveis.All(v => v.Chave != k)).Distinct().ToList();

    /// <summary>Troca os marcadores pelos valores. O que não tem valor fica como está (a tela avisa antes de enviar).</summary>
    public static string Preencher(string texto, IReadOnlyDictionary<string, string?> valores) =>
        Marcador().Replace(texto, m => valores.TryGetValue(m.Groups[1].Value, out var v) && v is not null ? v : m.Value);

    /// <summary>Marcadores que continuam sem valor depois de preencher.</summary>
    public static List<string> Faltando(string texto, IReadOnlyDictionary<string, string?> valores) =>
        Marcadores(texto).Where(k => !valores.TryGetValue(k, out var v) || string.IsNullOrWhiteSpace(v)).Distinct().ToList();

    /// <summary>Rótulos padrão dos campos que o cadastro não nomeou ("Campo 1").</summary>
    public static List<CampoMensagem> CamposComRotulo(string texto, IReadOnlyList<CampoMensagem> cadastrados) =>
        Campos(texto).Select(c => cadastrados.FirstOrDefault(x => x.Chave == c) ?? new CampoMensagem(c, $"Campo {c[1..]}")).ToList();
}
