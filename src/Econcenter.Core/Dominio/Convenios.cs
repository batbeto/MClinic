namespace Econcenter.Core.Dominio;

/// <summary>
/// Situação da guia SP/SADT (V008). Caminho: aguardando autorização → autorizada → realizada → no lote → enviada
/// → paga (ou glosada / glosa parcial → recurso → paga ou glosada).
/// </summary>
public static class StatusGuia
{
    public const string Pendente = "pendente";
    public const string Autorizada = "autorizada";
    public const string Realizada = "realizada";
    public const string EmLote = "em_lote";
    public const string Enviada = "enviada";
    public const string Paga = "paga";
    public const string Glosada = "glosada";
    public const string GlosaParcial = "glosa_parcial";
    public const string Recurso = "recurso";

    public static readonly (string Valor, string Rotulo)[] Todos =
    [
        (Pendente, "Aguardando autorização"), (Autorizada, "Autorizada"), (Realizada, "Realizada"), (EmLote, "No lote"),
        (Enviada, "Enviada"), (Paga, "Paga"), (Glosada, "Glosada"), (GlosaParcial, "Glosa parcial"), (Recurso, "Em recurso"),
    ];

    public static string Rotulo(string s) => Todos.FirstOrDefault(t => t.Valor == s).Rotulo ?? s;

    public static string Classe(string s) => s switch
    {
        Pendente => "gs-pendente",
        Autorizada => "gs-autorizada",
        Realizada => "gs-realizada",
        EmLote or Enviada => "gs-lote",
        Paga => "gs-paga",
        Glosada or GlosaParcial => "gs-glosada",
        Recurso => "gs-recurso",
        _ => "gs-paga",
    };

    /// <summary>Já voltou da operadora (paga, glosada ou glosa parcial).</summary>
    public static bool Resolvida(string s) => s is Paga or Glosada or GlosaParcial;

    /// <summary>A Agenda ainda pode mexer (antes de entrar em lote).</summary>
    public static bool Aberta(string s) => s is Pendente or Autorizada or Realizada;
}

/// <summary>Situação do lote de faturamento (V001).</summary>
public static class StatusLote
{
    public const string Aberto = "aberto";
    public const string Enviado = "enviado";
    public const string Pago = "pago";
    public const string PagoParcial = "pago_parcial";

    public static string Rotulo(string s) => s switch
    {
        Aberto => "Aberto",
        "fechado" => "Fechado",
        Enviado => "Enviado",
        Pago => "Pago",
        PagoParcial => "Pago com glosa",
        _ => s,
    };

    public static string Classe(string s) => s switch
    {
        Aberto => "gs-autorizada",
        Enviado => "gs-lote",
        Pago => "gs-paga",
        _ => "gs-pendente",
    };
}

/// <summary>Como a clínica manda as guias para a operadora.</summary>
public static class FormaEnvioGuias
{
    public static readonly (string Valor, string Rotulo)[] Todas =
    [
        ("xml_portal", "Arquivo XML no portal da operadora"),
        ("webservice", "Webservice TISS (automático)"),
        ("digitacao", "Digitação no portal da operadora"),
    ];

    public static string Rotulo(string v) => Todas.FirstOrDefault(t => t.Valor == v).Rotulo ?? v;
}

/// <summary>Competência do lote: o mês do atendimento (1º dia).</summary>
public static class Competencia
{
    private static readonly string[] Meses =
        ["", "janeiro", "fevereiro", "março", "abril", "maio", "junho", "julho", "agosto", "setembro", "outubro", "novembro", "dezembro"];

    public static DateOnly DoDia(DateOnly d) => new(d.Year, d.Month, 1);

    /// <summary>"novembro/2026".</summary>
    public static string Rotulo(DateOnly competencia) => $"{Meses[competencia.Month]}/{competencia.Year}";
}
