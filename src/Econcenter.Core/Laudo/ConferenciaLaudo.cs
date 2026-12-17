namespace Econcenter.Core.Laudo;

public enum TipoAlertaConferencia { LadoTrocado, FraseRepetida, ConclusaoLadoSemEstrutura }

/// <summary>Um ponto que a médica precisa olhar antes de aprovar. Não bloqueia sozinho: a tela mostra e pede confirmação.</summary>
public sealed record AlertaConferencia(TipoAlertaConferencia Tipo, string? Estrutura, string Mensagem);

/// <summary>Estrutura como sai no laudo (nome e as linhas já preenchidas).</summary>
public sealed record EstruturaConferida(string Nome, IReadOnlyList<string> Linhas);

/// <summary>
/// Conferência automática antes de aprovar: compara o que está nos campos e no texto.
/// Pega o erro que a assinatura não pega (a assinatura prova autoria e integridade, não que o conteúdo está certo):
///   • lado do título da estrutura diferente do lado escrito na linha (rim direito com "à esquerda");
///   • a mesma frase duas vezes seguidas na mesma estrutura;
///   • conclusão citando um lado que nenhuma estrutura daquele lado menciona.
/// </summary>
public static class ConferenciaLaudo
{
    public static IReadOnlyList<AlertaConferencia> Conferir(IEnumerable<EstruturaConferida> estruturas, string? conclusao = null)
    {
        var lista = estruturas.ToList();
        var alertas = new List<AlertaConferencia>();
        foreach (var e in lista)
        {
            var ladoEstrutura = TermosCriticos.Lado(e.Nome);
            string? anterior = null;
            foreach (var linha in e.Linhas.Where(l => !string.IsNullOrWhiteSpace(l)))
            {
                if (ladoEstrutura is "direito" or "esquerdo" && TermosCriticos.Lado(linha) is { } ladoLinha && ladoLinha != ladoEstrutura && ladoLinha != "ambos")
                    alertas.Add(new(TipoAlertaConferencia.LadoTrocado, e.Nome,
                        $"{e.Nome}: a linha fala do lado {ladoLinha}. Confira se está na estrutura certa."));
                var normal = Normal(linha);
                if (normal == anterior)
                    alertas.Add(new(TipoAlertaConferencia.FraseRepetida, e.Nome, $"{e.Nome}: a mesma frase aparece duas vezes seguidas."));
                anterior = normal;
            }
        }
        if (TermosCriticos.Lado(conclusao) is { } ladoConclusao && ladoConclusao is "direito" or "esquerdo")
        {
            var temEstruturaDoLado = lista.Any(e => TermosCriticos.Lado(e.Nome) == ladoConclusao
                                                 || e.Linhas.Any(l => TermosCriticos.Lado(l) is { } x && (x == ladoConclusao || x == "ambos")));
            if (!temEstruturaDoLado)
                alertas.Add(new(TipoAlertaConferencia.ConclusaoLadoSemEstrutura, null,
                    $"A conclusão fala do lado {ladoConclusao}, mas nenhuma estrutura descreve esse lado. Confira o lado."));
        }
        return alertas;
    }

    private static string Normal(string s) => string.Join(' ', s.Trim().TrimEnd('.').ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));
}
