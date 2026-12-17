using Econcenter.Core.Dominio;

namespace Econcenter.Core.Laudo;

/// <summary>
/// Ciclo do laudo (situação clínica): quais mudanças são permitidas.
/// É a mesma tabela que o banco confere em econ.laudo_transicao_valida (V014): o app avisa antes,
/// o banco garante mesmo que alguém grave direto.
///
///   rascunho (em elaboração) → pronto → com_medica → assinado → entregue
///   pronto / com_medica → assinado
///   pronto / com_medica → rascunho        devolver para corrigir
///   assinado / entregue → rascunho        retificar (só quem tem ld_retificar; o texto anterior fica em laudo_versoes)
/// </summary>
public static class CicloLaudo
{
    public const string Rascunho = "rascunho";
    public const string Pronto = "pronto";
    public const string ComMedica = "com_medica";
    public const string Assinado = "assinado";
    public const string Entregue = "entregue";

    public static readonly IReadOnlyList<string> Situacoes = [Rascunho, Pronto, ComMedica, Assinado, Entregue];

    public static readonly IReadOnlyList<(string De, string Para)> Mudancas =
    [
        (Rascunho, Pronto), (Pronto, ComMedica), (Pronto, Assinado), (ComMedica, Assinado), (Assinado, Entregue),
        (Pronto, Rascunho), (ComMedica, Rascunho), (Assinado, Rascunho), (Entregue, Rascunho),
    ];

    public static bool PodeMudar(string de, string para) => Mudancas.Contains((de, para));

    /// <summary>Reabrir um laudo assinado ou entregue é retificação (permissão ld_retificar).</summary>
    public static bool EhRetificacao(string de, string para) => para == Rascunho && de is Assinado or Entregue;

    /// <summary>Conteúdo (linhas, estruturas, conclusão) só muda em elaboração.</summary>
    public static bool ConteudoEditavel(string situacao) => situacao == Rascunho;

    public static void Exigir(string de, string para, bool podeRetificar = false)
    {
        if (!PodeMudar(de, para))
            throw new RegraNegocioException($"Este laudo está {Rotulo(de)}: não dá para passar para {Rotulo(para)}.");
        if (EhRetificacao(de, para) && !podeRetificar)
            throw new RegraNegocioException("Laudo assinado só pode ser reaberto por quem pode retificar.");
    }

    public static string Rotulo(string s) => s switch
    {
        Rascunho => "em elaboração",
        Pronto => "pronto",
        ComMedica => "com a médica",
        Assinado => "assinado",
        Entregue => "entregue",
        _ => s,
    };
}
