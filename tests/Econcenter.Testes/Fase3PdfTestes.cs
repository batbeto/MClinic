using Econcenter.Core.Dominio;
using Econcenter.Core.Laudo;
using Econcenter.Dados;
using Econcenter.Dados.Impressao;
using Econcenter.Dados.Repositorios;

namespace Econcenter.Testes;

public class PdfLaudoTestes
{
    private static DocumentoLaudo Exemplo(int consideracoesLongas = 0)
    {
        var l = new LaudoEdicao
        {
            Id = 1, Codigo = "LD-000123", Exame = "Abdome total", Titulo = "ULTRASSONOGRAFIA DO ABDOME TOTAL",
            Tecnica = "Exame realizado com transdutor convexo multifrequencial de alta resolução.", Conclusao = "esteatose hepática grau leve",
            Rodape = "*Obrigado por referir este paciente.",
        };
        foreach (var n in new[] { "Fígado", "Vesícula biliar", "Pâncreas", "Baço", "Rins" })
            l.Estruturas.Add(new EstruturaLaudoEdicao
            {
                Nome = n,
                Linhas = [new() { Texto = $"{n} de dimensões normais, contornos regulares e ecotextura homogênea." },
                          new() { Texto = "Medida: {c1} cm.", Campos = [new() { Chave = "c1", Tipo = TipoCampo.Numero, Unidade = "cm" }], Valores = new() { ["c1"] = "10,2" } },
                          new() { Texto = "Linha desligada.", Impressa = false }],
            });
        for (var i = 0; i < consideracoesLongas; i++)
            l.Soltas.Add(new LinhaLaudoEdicao { Posicao = PosicaoLinha.AntesConclusao, Tipo = TipoLinha.Consideracao, Texto = string.Join(" ", Enumerable.Repeat("consideração longa digitada pela médica", 14)) });
        var cab = new CabecalhoLaudo(7, "AT-000451", new DateTime(2026, 11, 27, 14, 0, 0), 3, "PAC-000318", "Maria das Graças Silva",
                                     new DateOnly(1972, 3, 2), "Particular", "Dr. Paulo Medeiros", "laudo");
        var c = new DadosClinica { Nome = "Clínica Exemplo", Slogan = "Ultrassonografia", ProfissionalNome = "Dra. Exemplo", ProfissionalCrm = "1234", ProfissionalUf = "RN", Cidade = "Caicó", Uf = "RN" };
        return new(c, null, cab, l);
    }

    [Fact]
    public void Gera_pdf_a4_de_uma_pagina()
    {
        var pdf = PdfLaudo.Gerar(Exemplo());
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
        Assert.Single(PdfLaudo.Imagens(Exemplo(), 40));
    }

    [Fact]
    public void Laudo_longo_quebra_em_mais_paginas()
    {
        var paginas = PdfLaudo.Imagens(Exemplo(consideracoesLongas: 12), 40);
        Assert.True(paginas.Count >= 2);
        var pasta = Path.Combine(Path.GetTempPath(), "econcenter-pdf");
        Directory.CreateDirectory(pasta);
        File.WriteAllBytes(Path.Combine(pasta, "laudo-longo.pdf"), PdfLaudo.Gerar(Exemplo(consideracoesLongas: 12)));
        for (var i = 0; i < Math.Min(2, paginas.Count); i++)
            File.WriteAllBytes(Path.Combine(pasta, $"pagina-{i + 1}.png"), PdfLaudo.Imagens(Exemplo(consideracoesLongas: 12), 80)[i]);
    }

    [Theory]
    [InlineData("ULTRASSONOGRAFIA DO ABDOME TOTAL", "Abdome total")]
    [InlineData("ULTRASSONOGRAFIA DA TIREOIDE", "Tireoide")]
    [InlineData("", "Exame avulso")]
    public void Titulo_grande_sem_caixa_alta(string titulo, string esperado) =>
        Assert.Equal(esperado, PdfLaudo.TituloCurto(new LaudoEdicao { Titulo = titulo, Exame = "Exame avulso" }));

    [Fact]
    public void Cor_suave_da_conclusao() => Assert.Equal("#E7EBEB", PdfLaudo.Clarear("#0F3B3A", 0.9));
}
