using System.Text;

namespace Econcenter.Core.Laudo;

public enum PosicaoLinha { Inicio, Estrutura, AntesConclusao, Conclusao, Fim }
public enum TipoLinha { Frase, Manual, Consideracao }

/// <summary>Uma estrutura do laudo (Fígado, Baço...). Desligada não imprime; removida nem aparece.</summary>
public sealed record EstruturaParaMontar(long Id, string Nome, string? TituloImpresso = null, bool Impressa = true,
                                         bool Removida = false, int Ordem = 0)
{
    public string Titulo => string.IsNullOrWhiteSpace(TituloImpresso) ? Nome.Trim().ToUpperInvariant() : TituloImpresso.Trim();
}

/// <summary>Uma linha do laudo: frase do modelo/biblioteca, linha digitada ou consideração.</summary>
public sealed record LinhaParaMontar
{
    public PosicaoLinha Posicao { get; init; } = PosicaoLinha.Estrutura;
    public long? EstruturaId { get; init; }
    public TipoLinha Tipo { get; init; } = TipoLinha.Frase;
    public string Texto { get; init; } = "";
    public IReadOnlyList<CampoLaudo> Campos { get; init; } = [];
    public IReadOnlyDictionary<string, string?> Valores { get; init; } = new Dictionary<string, string?>();
    public bool Impressa { get; init; } = true;
    public bool Removida { get; init; }
    public int Ordem { get; init; }

    /// <summary>Texto como sai na folha: campos preenchidos; o que foi digitado é normalizado.</summary>
    public string TextoFinal()
    {
        var t = TextoLaudo.Preencher(Texto, Campos, Valores);
        return Tipo == TipoLinha.Frase ? TextoLaudo.QuebrarPalavrasLongas(t.Trim()) : TextoLaudo.Normalizar(t);
    }
}

public sealed record LaudoParaMontar
{
    public string? Titulo { get; init; }
    public string? Tecnica { get; init; }
    public IReadOnlyList<EstruturaParaMontar> Estruturas { get; init; } = [];
    public IReadOnlyList<LinhaParaMontar> Linhas { get; init; } = [];
    /// <summary>Conclusão escolhida/digitada (usada se não houver linhas na posição "conclusão").</summary>
    public string? Conclusao { get; init; }
    public string? Rodape { get; init; }
}

public enum TipoBloco { Titulo, Tecnica, Consideracao, TituloEstrutura, Linha, TituloConclusao, Conclusao, Rodape }

public sealed record BlocoLaudo(TipoBloco Tipo, string Texto, long? EstruturaId = null);

public sealed record LaudoMontado(IReadOnlyList<BlocoLaudo> Blocos)
{
    /// <summary>Estruturas que saem na folha (2 colunas quando são mais de 3).</summary>
    public int EstruturasImpressas => Blocos.Count(b => b.Tipo == TipoBloco.TituloEstrutura);

    /// <summary>Texto inteiro como sai na impressão: é o que vai para laudos.texto_final e laudo_versoes.</summary>
    public string TextoFinal()
    {
        var sb = new StringBuilder();
        foreach (var b in Blocos)
        {
            if (b.Tipo is TipoBloco.TituloEstrutura or TipoBloco.TituloConclusao or TipoBloco.Rodape && sb.Length > 0) sb.AppendLine();
            sb.AppendLine(b.Texto);
        }
        return sb.ToString().TrimEnd();
    }
}

/// <summary>
/// Monta o laudo na ordem da folha: título, técnica, considerações do início, estruturas com as linhas
/// impressas, considerações antes da conclusão, CONCLUSÃO, considerações finais e rodapé.
/// Linha/estrutura desligada não sai; removida não aparece em lugar nenhum.
/// </summary>
public static class MontadorLaudo
{
    public const string TituloConclusao = "CONCLUSÃO";

    public static LaudoMontado Montar(LaudoParaMontar l)
    {
        var blocos = new List<BlocoLaudo>();
        var visiveis = l.Linhas.Where(x => x.Impressa && !x.Removida).ToList();

        IEnumerable<BlocoLaudo> Soltas(PosicaoLinha p) => visiveis.Where(x => x.Posicao == p).OrderBy(x => x.Ordem)
            .Select(x => x.TextoFinal()).Where(t => t.Length > 0).Select(t => new BlocoLaudo(TipoBloco.Consideracao, t));

        if (!string.IsNullOrWhiteSpace(l.Titulo)) blocos.Add(new(TipoBloco.Titulo, l.Titulo.Trim()));
        if (!string.IsNullOrWhiteSpace(l.Tecnica)) blocos.Add(new(TipoBloco.Tecnica, l.Tecnica.Trim()));
        blocos.AddRange(Soltas(PosicaoLinha.Inicio));

        foreach (var e in l.Estruturas.Where(e => e.Impressa && !e.Removida).OrderBy(e => e.Ordem))
        {
            var linhas = visiveis.Where(x => x.Posicao == PosicaoLinha.Estrutura && x.EstruturaId == e.Id).OrderBy(x => x.Ordem)
                .Select(x => (x.Tipo, Texto: x.TextoFinal())).Where(x => x.Texto.Length > 0).ToList();
            if (linhas.Count == 0) continue;
            blocos.Add(new(TipoBloco.TituloEstrutura, e.Titulo, e.Id));
            blocos.AddRange(linhas.Select(x => new BlocoLaudo(x.Tipo == TipoLinha.Consideracao ? TipoBloco.Consideracao : TipoBloco.Linha, x.Texto, e.Id)));
        }

        blocos.AddRange(Soltas(PosicaoLinha.AntesConclusao));

        var conclusao = visiveis.Where(x => x.Posicao == PosicaoLinha.Conclusao).OrderBy(x => x.Ordem)
            .Select(x => x.TextoFinal()).Where(t => t.Length > 0).ToList();
        if (conclusao.Count == 0 && TextoLaudo.Normalizar(l.Conclusao) is { Length: > 0 } c) conclusao.Add(c);
        blocos.Add(new(TipoBloco.TituloConclusao, TituloConclusao));
        blocos.AddRange(conclusao.Select(t => new BlocoLaudo(TipoBloco.Conclusao, t)));

        blocos.AddRange(Soltas(PosicaoLinha.Fim));
        if (!string.IsNullOrWhiteSpace(l.Rodape)) blocos.Add(new(TipoBloco.Rodape, l.Rodape.Trim()));
        return new(blocos);
    }
}

/// <summary>Resultado de "Espaço na folha".</summary>
public sealed record EstimativaPagina(int Percentual, int Paginas, bool DuasColunas)
{
    public bool PassaDeUmaPagina => Percentual > 100;

    public string Texto => Paginas == 1
        ? $"Cabe em 1 página A4 ({Percentual}% ocupada)."
        : $"Vai ocupar {Paginas} páginas A4. A partir da página 2 sai um cabeçalho curto (paciente, exame e \"Continuação\"), sem cortar frases no meio.";

    public const string Dica = "Para caber em 1 página: desmarque linhas que não precisam sair ou encurte as considerações.";
}

/// <summary>
/// Estimativa da área útil do A4 do laudo (mesmos números do protótipo): ~700 px de corpo por página,
/// linha de 19 px; 100 caracteres por linha, ou 46 por coluna quando há mais de 3 estruturas (2 colunas).
/// </summary>
public static class EstimadorPagina
{
    public const double AreaUtil = 700;
    private const double AlturaLinha = 19, TituloEstrutura = 22, Fixos = 60;
    private const int CaracteresLinha = 100, CaracteresColuna = 46, CaracteresConclusao = 85, CaracteresRodape = 120;

    public static EstimativaPagina Estimar(LaudoMontado laudo)
    {
        var b = laudo.Blocos;
        var duas = laudo.EstruturasImpressas > 3;
        var cpl = duas ? CaracteresColuna : CaracteresLinha;

        double corpo = 0;
        foreach (var x in b.Where(x => x.EstruturaId is not null))
            corpo += x.Tipo == TipoBloco.TituloEstrutura ? TituloEstrutura : AlturaLinha * Linhas(x.Texto, cpl);
        if (duas) corpo = corpo / 2 + 20;

        var consideracoes = b.Where(x => x.Tipo == TipoBloco.Consideracao && x.EstruturaId is null)
                             .Sum(x => AlturaLinha * Linhas(x.Texto, CaracteresLinha));
        var conclusao = 21 * b.Where(x => x.Tipo == TipoBloco.Conclusao).Sum(x => Linhas(x.Texto, CaracteresConclusao));
        var rodape = 20 * b.Where(x => x.Tipo == TipoBloco.Rodape).Sum(x => Linhas(x.Texto, CaracteresRodape));

        var ocupado = corpo + consideracoes + Fixos + conclusao + rodape;
        var pct = (int)Math.Round(ocupado / AreaUtil * 100);
        return new(pct, Math.Max(1, (int)Math.Ceiling(ocupado / AreaUtil)), duas);
    }

    public static EstimativaPagina Estimar(LaudoParaMontar laudo) => Estimar(MontadorLaudo.Montar(laudo));

    private static int Linhas(string texto, int cpl) => Math.Max(1, (int)Math.Ceiling(texto.Length / (double)cpl));
}
