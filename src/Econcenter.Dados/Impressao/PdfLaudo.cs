using System.Globalization;
using Econcenter.Core.Dominio;
using Econcenter.Core.Laudo;
using Econcenter.Dados.Repositorios;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Econcenter.Dados.Impressao;

/// <summary>Tudo o que vai na folha de um laudo.</summary>
public sealed record DocumentoLaudo(DadosClinica Clinica, byte[]? Logo, CabecalhoLaudo Atendimento, LaudoEdicao Laudo);

/// <summary>
/// Laudo em PDF A4 no visual aprovado (docs/prototipo/LaudoPagina1.dc.html), sem página de imagens:
/// faixa fina na cor da clínica, logo (ou inicial), título do exame grande sem caixa alta + etiqueta
/// "ULTRASSONOGRAFIA" + técnica, quadro de dados do paciente, estruturas com título pequeno na cor da clínica
/// (2 colunas quando são mais de 3), conclusão em destaque com barra lateral, rodapé com código e página.
/// Regras: margens fixas; nenhuma frase cortada entre páginas; título de estrutura nunca sozinho no pé da página;
/// "CONCLUSÃO" nunca separada do texto; da página 2 em diante cabeçalho curto (paciente, exame, "Continuação")
/// e "Página X de Y"; quebra por caractere quando a palavra não cabe na coluna.
/// </summary>
public static class PdfLaudo
{
    private const float Margem = 39;           // 52 px do protótipo (794 px = 595 pt)
    private const float Fonte = 9.4f;          // 12.5 px
    private const string TextoForte = "#102020", TextoNormal = "#253232", TextoSuave = "#6B7877", CorLinha = "#E4EBEA", FundoSuave = "#F7FAFA";
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    static PdfLaudo()
    {
        // Community: gratuita para empresas com receita anual bruta abaixo de US$ 1 milhão (caso da clínica).
        QuestPDF.Settings.License = LicenseType.Community;
        // Usa as fontes do Windows (Segoe UI); se faltar alguma, cai numa parecida em vez de travar a impressão.
        QuestPDF.Settings.UseSystemFonts = true;
        QuestPDF.Settings.ThrowOnMissingFontFamilies = false;
    }

    public static byte[] Gerar(DocumentoLaudo d) => Documento([d]).GeneratePdf();

    /// <summary>Vários laudos do mesmo atendimento num PDF só ("Imprimir os laudos do atendimento").</summary>
    public static byte[] Gerar(IReadOnlyList<DocumentoLaudo> laudos) => Documento(laudos).GeneratePdf();

    /// <summary>Páginas em imagem PNG, para a prévia de impressão na tela.</summary>
    public static IReadOnlyList<byte[]> Imagens(DocumentoLaudo d, int dpi = 110) =>
        Documento([d]).GenerateImages(new ImageGenerationSettings { RasterDpi = dpi, ImageFormat = ImageFormat.Png }).ToList();

    private static Document Documento(IReadOnlyList<DocumentoLaudo> laudos) => Document.Create(doc =>
    {
        foreach (var d in laudos) doc.Page(p => Pagina(p, d));
    }).WithMetadata(new DocumentMetadata
    {
        Title = laudos.Count == 1 ? $"{laudos[0].Laudo.Codigo} · {laudos[0].Laudo.Exame}" : $"Laudos {laudos[0].Atendimento.AtendimentoCodigo}",
        Author = laudos[0].Clinica.Nome, Creator = laudos[0].Clinica.Nome,
    });

    private static void Pagina(PageDescriptor page, DocumentoLaudo d)
    {
        var cor = Cores.HexValido(d.Clinica.CorLaudo) ? d.Clinica.CorLaudo : DadosClinica.CorPadrao;
        var suave = Clarear(cor, 0.9);
        page.Size(PageSizes.A4);
        page.Margin(0);
        page.PageColor(Colors.White);
        page.DefaultTextStyle(t => t.FontFamily("Segoe UI", "Inter", "Arial").FontSize(Fonte).FontColor(TextoNormal).LineHeight(1.45f));

        page.Header().Column(h =>
        {
            h.Item().Height(4.5f).Background(cor);
            h.Item().ShowOnce().PaddingHorizontal(Margem).PaddingTop(18).Element(c => CabecalhoCompleto(c, d, cor, suave));
            h.Item().SkipOnce().PaddingHorizontal(Margem).PaddingTop(14).PaddingBottom(6).Element(c => CabecalhoCurto(c, d, cor));
        });

        page.Content().PaddingHorizontal(Margem).PaddingTop(12).PaddingBottom(10).Column(col =>
        {
            col.Spacing(9);
            if (!d.Laudo.UsaEstrutura) Livre(col, d.Laudo.TextoLivre);
            else Estruturado(col, d.Laudo.Montar(), cor, suave);

            if (!string.IsNullOrWhiteSpace(d.Laudo.Rodape) && !d.Laudo.UsaEstrutura)
                col.Item().Text(d.Laudo.Rodape).FontSize(7.9f).FontColor(TextoSuave);

            // Assinatura junto (nunca sozinha numa página nova sem nada)
            col.Item().PaddingTop(26).ShowEntire().Row(r =>
            {
                r.RelativeItem().AlignBottom().Text(t =>
                {
                    t.Line("As imagens do exame são entregues impressas pelo aparelho.").FontSize(7.9f).FontColor(TextoSuave);
                });
                r.ConstantItem(185).BorderTop(1.1f).BorderColor("#1B2626").PaddingTop(5).Column(s =>
                {
                    s.Item().Text(string.IsNullOrWhiteSpace(d.Clinica.ProfissionalNome) ? " " : d.Clinica.ProfissionalNome).Bold().FontColor(TextoForte);
                    s.Item().Text(d.Clinica.Registro).FontSize(8.2f).FontColor(TextoSuave);
                });
            });
        });

        page.Footer().Background(FundoSuave).BorderTop(0.75f).BorderColor(CorLinha).PaddingVertical(7).PaddingHorizontal(Margem).Row(r =>
        {
            r.RelativeItem().Text($"{d.Clinica.Nome} · {d.Laudo.Codigo}").FontSize(7.2f).FontColor("#8E9A99");
            r.AutoItem().Text(t =>
            {
                t.DefaultTextStyle(x => x.FontSize(7.2f).FontColor("#8E9A99"));
                t.Span("Página ");
                t.CurrentPageNumber();
                t.Span(" de ");
                t.TotalPages();
            });
        });
    }

    private static void CabecalhoCompleto(IContainer c, DocumentoLaudo d, string cor, string suave)
    {
        var a = d.Atendimento;
        c.Column(h =>
        {
            h.Spacing(11);
            h.Item().Row(r =>
            {
                r.RelativeItem().Row(m =>
                {
                    if (d.Logo is { Length: > 0 } logo) m.ConstantItem(112).Height(35).AlignMiddle().AlignLeft().Image(logo).FitArea();
                    else m.ConstantItem(35).Height(35).Background(suave).AlignCenter().AlignMiddle()
                          .Text(Inicial(d.Clinica.Nome)).FontSize(15).ExtraBold().FontColor(cor);
                    m.ConstantItem(10);
                    m.RelativeItem().AlignMiddle().Column(n =>
                    {
                        n.Item().Text(d.Clinica.Nome).FontSize(13.5f).Bold().FontColor(TextoForte).LineHeight(1.1f);
                        if (!string.IsNullOrWhiteSpace(d.Clinica.Slogan)) n.Item().Text(d.Clinica.Slogan).FontSize(8.2f).FontColor(TextoSuave);
                    });
                });
                r.RelativeItem().AlignRight().AlignMiddle().Text(t =>
                {
                    t.AlignRight();
                    t.DefaultTextStyle(x => x.FontSize(7.9f).FontColor(TextoSuave).LineHeight(1.5f));
                    if (d.Clinica.Endereco.Length > 0) t.Line(d.Clinica.Endereco);
                    if (d.Clinica.Contato.Length > 0) t.Span(d.Clinica.Contato);
                });
            });

            h.Item().PaddingTop(3).Row(r =>
            {
                r.RelativeItem().Column(t =>
                {
                    t.Item().AlignLeft().Background(suave).PaddingVertical(2).PaddingHorizontal(7)
                        .Text("ULTRASSONOGRAFIA").FontSize(7.5f).Bold().LetterSpacing(0.14f).FontColor(cor);
                    t.Item().PaddingTop(4).Text(TituloCurto(d.Laudo)).FontSize(19.5f).Bold().FontColor("#0E1E1E").LineHeight(1.1f);
                    if (!string.IsNullOrWhiteSpace(d.Laudo.Tecnica)) t.Item().PaddingTop(2).Text(d.Laudo.Tecnica).FontSize(8.2f).FontColor(TextoSuave);
                });
                r.AutoItem().AlignBottom().AlignRight().Column(t =>
                {
                    t.Item().AlignRight().Text(d.Laudo.Codigo).FontSize(9).Bold().FontColor(TextoForte);
                    t.Item().AlignRight().Text($"Realizado em {a.DataHora:dd/MM/yyyy}").FontSize(8.2f).FontColor(TextoSuave);
                });
            });

            (string, string)[] dados =
            [
                ("PACIENTE", a.PacienteNome), ("IDADE", a.Idade), ("REGISTRO", a.PacienteCodigo),
                ("MÉDICO SOLICITANTE", a.Solicitante ?? "Não informado"), ("CONVÊNIO", a.Convenio), ("ATENDIMENTO", a.AtendimentoCodigo),
            ];
            h.Item().Border(0.75f).BorderColor(CorLinha).Table(tb =>
            {
                tb.ColumnsDefinition(cd => { cd.RelativeColumn(2.2f); cd.RelativeColumn(); cd.RelativeColumn(); });
                foreach (var (rotulo, valor) in dados)
                    tb.Cell().Border(0.4f).BorderColor(CorLinha).Background(FundoSuave).PaddingVertical(6).PaddingHorizontal(9).Column(x =>
                    {
                        x.Item().Text(rotulo).FontSize(7.1f).Bold().LetterSpacing(0.1f).FontColor("#7F8C8B");
                        x.Item().Text(valor).FontSize(9.4f).SemiBold().FontColor(TextoForte);
                    });
            });
        });
    }

    /// <summary>Da página 2 em diante: paciente, exame e "Continuação".</summary>
    private static void CabecalhoCurto(IContainer c, DocumentoLaudo d, string cor) =>
        c.BorderBottom(0.75f).BorderColor(CorLinha).PaddingBottom(6).Row(r =>
        {
            r.RelativeItem().Text(t =>
            {
                t.Span(d.Atendimento.PacienteNome).Bold().FontColor(TextoForte);
                t.Span($"  ·  {d.Laudo.Exame}").FontColor(TextoSuave);
            });
            r.AutoItem().Text("Continuação").FontSize(8.2f).Bold().FontColor(cor);
        });

    private static void Estruturado(ColumnDescriptor col, LaudoMontado m, string cor, string suave)
    {
        var blocos = m.Blocos.ToList();
        var iPrimeiraSecao = PrimeiroIndice(blocos, TipoBloco.TituloEstrutura, TipoBloco.TituloConclusao);
        foreach (var b in blocos.Take(iPrimeiraSecao).Where(b => b.Tipo == TipoBloco.Consideracao))
            col.Item().ShowEntire().Background(FundoSuave).PaddingVertical(6).PaddingHorizontal(9).Text(b.Texto).FontColor("#3E4C4B");

        var secoes = blocos.Where(b => b.EstruturaId is not null).GroupBy(b => b.EstruturaId).Select(g => g.ToList()).ToList();
        if (secoes.Count > 0)
        {
            if (m.EstruturasImpressas > 3)
                col.Item().MultiColumn(mc =>
                {
                    mc.Columns(2);
                    mc.Spacing(18);
                    mc.BalanceHeight(true);
                    mc.Content().Column(c => { foreach (var s in secoes) Secao(c, s, cor); });
                });
            else
                col.Item().Column(c => { foreach (var s in secoes) Secao(c, s, cor); });
        }

        var iConc = PrimeiroIndice(blocos, TipoBloco.TituloConclusao);
        var iUltimaEst = blocos.FindLastIndex(b => b.EstruturaId is not null);
        foreach (var b in blocos.Where((b, i) => b.Tipo == TipoBloco.Consideracao && b.EstruturaId is null && i > iUltimaEst && i < iConc))
            col.Item().ShowEntire().Text(b.Texto).FontColor("#3E4C4B");

        // CONCLUSÃO nunca separada do texto
        var conclusao = blocos.Where(b => b.Tipo == TipoBloco.Conclusao).Select(b => b.Texto).ToList();
        col.Item().ShowEntire().Background(suave).BorderLeft(3).BorderColor(cor).PaddingVertical(10).PaddingHorizontal(13).Column(c =>
        {
            c.Item().Text(MontadorLaudo.TituloConclusao).FontSize(7.9f).Bold().LetterSpacing(0.12f).FontColor(cor);
            foreach (var t in conclusao.DefaultIfEmpty("—"))
                c.Item().PaddingTop(3).Text(t).FontSize(10.5f).SemiBold().FontColor("#0E1E1E").LineHeight(1.4f);
        });

        foreach (var b in blocos.Where((b, i) => i > iConc && b.Tipo == TipoBloco.Consideracao))
            col.Item().ShowEntire().Text(b.Texto).FontColor("#3E4C4B");
        foreach (var b in blocos.Where(b => b.Tipo == TipoBloco.Rodape))
            col.Item().Text(b.Texto).FontSize(7.9f).FontColor("#7F8C8B");
    }

    /// <summary>Uma estrutura: o título vai sempre junto da primeira linha; cada frase inteira (nunca cortada).</summary>
    private static void Secao(ColumnDescriptor c, IReadOnlyList<BlocoLaudo> s, string cor)
    {
        var titulo = s[0];
        var linhas = s.Skip(1).ToList();
        // Estrutura curta fica inteira na mesma coluna/página; a longa quebra entre frases (nunca no meio de uma)
        var item = c.Item().PaddingBottom(9);
        if (linhas.Count <= 6) item = item.ShowEntire();
        item.Column(sec =>
        {
            sec.Item().ShowEntire().Column(primeira =>
            {
                primeira.Item().PaddingBottom(3).Row(r =>
                {
                    r.ConstantItem(4.5f).AlignMiddle().Height(4.5f).Background(cor);
                    r.ConstantItem(6);
                    r.RelativeItem().Text(titulo.Texto).FontSize(7.9f).Bold().LetterSpacing(0.12f).FontColor(cor);
                });
                if (linhas.Count > 0) Linha(primeira, linhas[0]);
            });
            foreach (var l in linhas.Skip(1)) sec.Item().ShowEntire().Element(e => e.Column(x => Linha(x, l)));
        });
    }

    private static void Linha(ColumnDescriptor c, BlocoLaudo l) =>
        c.Item().PaddingBottom(1.5f).Text(l.Texto).FontColor(l.Tipo == TipoBloco.Consideracao ? "#3E4C4B" : TextoNormal);

    private static void Livre(ColumnDescriptor col, string texto)
    {
        foreach (var p in texto.Replace("\r", "").Split('\n'))
            col.Item().ShowEntire().Text(p.Length == 0 ? " " : TextoLaudo.QuebrarPalavrasLongas(p));
    }

    private static int PrimeiroIndice(List<BlocoLaudo> blocos, params TipoBloco[] tipos)
    {
        var i = blocos.FindIndex(b => tipos.Contains(b.Tipo));
        return i < 0 ? blocos.Count : i;
    }


    /// <summary>Título grande sem caixa alta: "Abdome total" (o título impresso do modelo fica em maiúsculas no texto final).</summary>
    public static string TituloCurto(LaudoEdicao l)
    {
        var t = (l.Titulo ?? "").Trim();
        if (t.StartsWith("ULTRASSONOGRAFIA", StringComparison.OrdinalIgnoreCase)) t = t["ULTRASSONOGRAFIA".Length..].Trim();
        foreach (var p in new[] { "DO ", "DA ", "DOS ", "DAS ", "DE " })
            if (t.StartsWith(p, StringComparison.OrdinalIgnoreCase)) { t = t[p.Length..]; break; }
        if (t.Length == 0) return l.Exame;
        t = t.ToLower(PtBr);
        return char.ToUpper(t[0], PtBr) + t[1..];
    }

    private static string Inicial(string nome) => string.IsNullOrWhiteSpace(nome) ? "•" : nome.Trim()[0].ToString().ToUpper(PtBr);

    /// <summary>Mistura a cor com branco (fundo suave da conclusão e da etiqueta).</summary>
    public static string Clarear(string hex, double quanto)
    {
        int C(int i) => int.Parse(hex.AsSpan(1 + i * 2, 2), NumberStyles.HexNumber);
        string M(int v) => ((int)Math.Round(v + (255 - v) * quanto)).ToString("X2");
        return $"#{M(C(0))}{M(C(1))}{M(C(2))}";
    }
}
