namespace Econcenter.Core.Laudo;

/// <summary>Quem a pessoa conferiu na tela antes de mandar. O envio só sai se continuar igual ao cadastro.</summary>
public sealed record ConfirmacaoEnvio(long PacienteId, string Telefone);

/// <summary>Um exame na tela "Conferir antes de assinar".</summary>
public sealed record ExameConferido(long AtendimentoExameId, string Exame, bool Aberto, IReadOnlyList<string> Alertas, IReadOnlyList<string> Destaques)
{
    /// <summary>Precisa de um "conferi" próprio: não foi aberto ou tem alerta.</summary>
    public bool PedeCiencia => !Aberto || Alertas.Count > 0;
}

/// <summary>Regras da saída do laudo (Onda 1): destinatário, conferência antes de assinar e confirmação em lote.</summary>
public static class SaidaSegura
{
    /// <summary>Telefone só com o fim à mostra: "…-4321".</summary>
    public static string TelefoneMascarado(string? telefone)
    {
        var d = new string((telefone ?? "").Where(char.IsDigit).ToArray());
        return d.Length >= 4 ? "…-" + d[^4..] : "sem número";
    }

    /// <summary>Sugestão com número ou lado (direito/esquerdo) não entra em "Confirmar todas": é uma por uma.</summary>
    public static bool ConfirmaUmaPorUma(params string?[] textos) =>
        textos.Any(t => !string.IsNullOrEmpty(t) && (t.Any(char.IsDigit) || TermosCriticos.Lado(t) is not null));

    public static ExameConferido Conferir(long atendimentoExameId, string exame, bool aberto, LaudoParaMontar laudo, string? textoLivre = null, int camposVazios = 0)
    {
        var alertas = new List<string>();
        if (camposVazios > 0) alertas.Add(camposVazios == 1 ? "Há 1 campo vazio." : $"Há {camposVazios} campos vazios.");
        string texto;
        if (textoLivre is not null) texto = textoLivre;
        else
        {
            var visiveis = laudo.Linhas.Where(l => l.Impressa && !l.Removida).OrderBy(l => l.Ordem).ToList();
            var estruturas = laudo.Estruturas.Where(e => e.Impressa && !e.Removida)
                .Select(e => new EstruturaConferida(e.Nome, visiveis.Where(l => l.Posicao == PosicaoLinha.Estrutura && l.EstruturaId == e.Id)
                                                                    .Select(l => l.TextoFinal()).ToList()));
            var montado = MontadorLaudo.Montar(laudo);
            var conclusao = string.Join(" ", montado.Blocos.Where(b => b.Tipo == TipoBloco.Conclusao).Select(b => b.Texto));
            alertas.AddRange(ConferenciaLaudo.Conferir(estruturas, conclusao).Select(a => a.Mensagem));
            texto = string.Join("\n", montado.Blocos.Where(b => b.Tipo is TipoBloco.Linha or TipoBloco.Consideracao or TipoBloco.Conclusao).Select(b => b.Texto));
        }
        // lado e medidas, para reler (a negação aparece demais e esconderia o resto)
        var destaques = TermosCriticos.Encontrar(texto).Where(t => t.Tipo != TipoTermoCritico.Negacao).Select(t => t.Texto).Distinct().ToList();
        return new(atendimentoExameId, exame, aberto, alertas, destaques);
    }

    public static bool PodeAssinar(IEnumerable<ExameConferido> exames, IReadOnlySet<long> cientes) =>
        exames.All(e => !e.PedeCiencia || cientes.Contains(e.AtendimentoExameId));
}
