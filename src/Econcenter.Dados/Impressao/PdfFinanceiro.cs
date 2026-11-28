using System.Globalization;
using Econcenter.Core.Dominio;
using Econcenter.Dados.Repositorios;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Econcenter.Dados.Impressao;

/// <summary>O que vai no PDF do Financeiro: relatório detalhado de um período e, no "Fechar caixa do dia", o caixa por forma.</summary>
public sealed record DocumentoFinanceiro(DadosClinica Clinica, string Titulo, string Periodo, IReadOnlyList<LinhaRelatorio> Linhas,
                                         IReadOnlyList<RecebidoForma>? Caixa = null, DateTime? GeradoEm = null);

/// <summary>
/// Relatório detalhado em PDF A4 (Financeiro › Relatório detalhado › Imprimir / PDF e "Fechar caixa do dia"):
/// faixa na cor da clínica, nome da clínica, título e período; caixa por forma (quando houver);
/// um bloco por dia com hora, atendimento, paciente, exames, pagamento e valor; total geral; "Página X de Y".
/// </summary>
public static class PdfFinanceiro
{
    private const float Margem = 36;
    private const string TextoForte = "#102020", TextoSuave = "#5F6E6D", CorLinha = "#E4EBEA", Fundo = "#F1F8F7";
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly string[] Semana = ["Domingo", "Segunda", "Terça", "Quarta", "Quinta", "Sexta", "Sábado"];

    static PdfFinanceiro()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.UseSystemFonts = true;
        QuestPDF.Settings.ThrowOnMissingFontFamilies = false;
    }

    public static byte[] Gerar(DocumentoFinanceiro d) => Documento(d).GeneratePdf();

    /// <summary>Páginas em PNG (conferência nos testes).</summary>
    public static IReadOnlyList<byte[]> Imagens(DocumentoFinanceiro d, int dpi = 90) =>
        Documento(d).GenerateImages(new ImageGenerationSettings { RasterDpi = dpi, ImageFormat = ImageFormat.Png }).ToList();

    private static Document Documento(DocumentoFinanceiro d) => Document.Create(doc => doc.Page(p => Pagina(p, d)))
        .WithMetadata(new DocumentMetadata { Title = $"{d.Titulo} · {d.Periodo}", Author = d.Clinica.Nome, Creator = d.Clinica.Nome });

    private static string Exames(int n) => n == 1 ? "1 exame" : $"{n} exames";

    private static string R(decimal v) => "R$ " + v.ToString("#,##0.00", PtBr);

    private static void Pagina(PageDescriptor page, DocumentoFinanceiro d)
    {
        var cor = Cores.HexValido(d.Clinica.CorLaudo) ? d.Clinica.CorLaudo : DadosClinica.CorPadrao;
        page.Size(PageSizes.A4);
        page.Margin(0);
        page.PageColor(Colors.White);
        page.DefaultTextStyle(t => t.FontFamily("Segoe UI", "Inter", "Arial").FontSize(9).FontColor(TextoForte));

        page.Header().Column(h =>
        {
            h.Item().Height(4.5f).Background(cor);
            h.Item().PaddingHorizontal(Margem).PaddingTop(16).PaddingBottom(8).Row(r =>
            {
                r.RelativeItem().Column(c =>
                {
                    c.Item().Text(d.Clinica.Nome).FontSize(9).SemiBold().FontColor(cor);
                    c.Item().Text(d.Titulo).FontSize(16).Bold();
                    c.Item().Text(d.Periodo).FontSize(10).FontColor(TextoSuave);
                });
                r.AutoItem().AlignBottom().Text($"Gerado em {(d.GeradoEm ?? DateTime.Now):dd/MM/yyyy HH:mm}").FontSize(8).FontColor(TextoSuave);
            });
        });

        page.Content().PaddingHorizontal(Margem).PaddingTop(6).Column(col =>
        {
            col.Spacing(12);
            var total = d.Linhas.Sum(l => l.Valor);
            col.Item().Background(Fundo).Padding(10).Row(r =>
            {
                r.RelativeItem().Text(t => { t.Span("Atendimentos  ").FontColor(TextoSuave); t.Span(d.Linhas.Count.ToString(PtBr)).Bold(); });
                r.RelativeItem().Text(t => { t.Span("Exames  ").FontColor(TextoSuave); t.Span(d.Linhas.Sum(l => l.QtdExames).ToString(PtBr)).Bold(); });
                r.RelativeItem().AlignRight().Text(t => { t.Span("Receita  ").FontColor(TextoSuave); t.Span(R(total)).Bold().FontSize(11); });
            });

            if (d.Caixa is { } caixa)
                col.Item().ShowEntire().Column(c =>
                {
                    c.Item().Text("CAIXA DO DIA · RECEBIDO POR FORMA").FontSize(8).Bold().FontColor(cor).LetterSpacing(0.08f);
                    if (caixa.Count == 0) c.Item().PaddingTop(4).Text("Nenhum pagamento de atendimento finalizado neste dia.").FontColor(TextoSuave);
                    foreach (var f in caixa)
                        c.Item().BorderBottom(0.6f).BorderColor(CorLinha).PaddingVertical(4).Row(r =>
                        {
                            r.RelativeItem().Text($"{f.Forma} · {f.Atendimentos} {(f.Atendimentos == 1 ? "atendimento" : "atendimentos")}");
                            r.AutoItem().Text(R(f.Total)).SemiBold();
                        });
                    c.Item().PaddingTop(4).Row(r =>
                    {
                        r.RelativeItem().Text("Total recebido").Bold();
                        r.AutoItem().Text(R(caixa.Sum(f => f.Total))).Bold().FontSize(11);
                    });
                });

            if (d.Linhas.Count == 0)
                col.Item().Text("Nenhum atendimento realizado neste dia ou período.").FontColor(TextoSuave);

            foreach (var dia in d.Linhas.GroupBy(l => l.Dia).OrderBy(g => g.Key))
            {
                var itens = dia.OrderBy(l => l.DataHora).ToList();
                col.Item().Column(bloco =>
                {
                    bloco.Item().Background(Fundo).PaddingVertical(5).PaddingHorizontal(8).Row(r =>
                    {
                        r.RelativeItem().Text($"{Semana[(int)dia.Key.DayOfWeek]}, {dia.Key:dd/MM/yyyy}").Bold();
                        r.AutoItem().Text($"{itens.Count} {(itens.Count == 1 ? "atendimento" : "atendimentos")} · {Exames(itens.Sum(i => i.QtdExames))} ·{R(itens.Sum(i => i.Valor))}").SemiBold();
                    });
                    bloco.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(36); c.ConstantColumn(64); c.RelativeColumn(3); c.RelativeColumn(4); c.RelativeColumn(2); c.ConstantColumn(66);
                        });
                        t.Header(h =>
                        {
                            foreach (var (txt, dir) in new[] { ("Hora", false), ("Atendimento", false), ("Paciente", false), ("Exames", false), ("Pagamento", false), ("Valor", true) })
                            {
                                var cel = h.Cell().BorderBottom(0.8f).BorderColor(CorLinha).PaddingVertical(4).PaddingHorizontal(3);
                                (dir ? cel.AlignRight() : cel).Text(txt).FontSize(8).SemiBold().FontColor(TextoSuave);
                            }
                        });
                        foreach (var i in itens)
                        {
                            IContainer Cel() => t.Cell().BorderBottom(0.5f).BorderColor(CorLinha).PaddingVertical(4).PaddingHorizontal(3);
                            Cel().Text(i.DataHora.ToString("HH:mm"));
                            Cel().Text(i.AtendimentoCodigo).SemiBold().FontColor(cor);
                            Cel().Text(i.PacienteNome);
                            Cel().Text(i.Exames);
                            Cel().Text(i.Pagamento);
                            Cel().AlignRight().Text(R(i.Valor)).SemiBold();
                        }
                    });
                });
            }

            if (d.Linhas.Count > 0)
                col.Item().AlignRight().Text(t => { t.Span("Total do período  ").FontColor(TextoSuave); t.Span(R(total)).Bold().FontSize(12); });
        });

        page.Footer().PaddingHorizontal(Margem).PaddingBottom(18).Row(r =>
        {
            r.RelativeItem().Text("Conta como receita o exame realizado (atendimento Finalizou). Cancelados e faltas não entram.").FontSize(7.5f).FontColor(TextoSuave);
            r.AutoItem().Text(t =>
            {
                t.DefaultTextStyle(s => s.FontSize(7.5f).FontColor(TextoSuave));
                t.Span("Página "); t.CurrentPageNumber(); t.Span(" de "); t.TotalPages();
            });
        });
    }
}
