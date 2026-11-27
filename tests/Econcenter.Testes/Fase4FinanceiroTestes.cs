using Econcenter.Core.Dominio;
using Econcenter.Dados;
using Econcenter.Dados.Impressao;
using Econcenter.Dados.Repositorios;
using Npgsql;

namespace Econcenter.Testes;

/// <summary>Fase 4: Financeiro — relatório por atendimento, caixa do dia, convênios, despesas por vencimento e PDF.</summary>
[Collection("banco")]
public class Fase4FinanceiroTestes
{
    private static BancoEconcenter B => BancoTeste.Banco;

    /// <summary>Um dia só do teste, longe no futuro (o banco de teste guarda tudo).</summary>
    private static DateOnly DiaUnico() => new DateOnly(2100, 1, 1).AddDays(Random.Shared.Next(0, 300_000));

    private static async Task Exec(string sql, params (string, object?)[] p)
    {
        await using var con = await B.AbrirAsync();
        await using var c = new NpgsqlCommand(sql, con);
        foreach (var (n, v) in p) c.Parameters.AddWithValue(n, v ?? DBNull.Value);
        await c.ExecuteNonQueryAsync();
    }

    [FatoBanco]
    public async Task Relatorio_caixa_e_convenios_contam_so_finalizou()
    {
        var dia = DiaUnico();
        var dt = dia.ToDateTime(new TimeOnly(14, 0));
        var (_, at1, _) = await LaudoEstruturadoBancoTestes.CriarAtendimento(dt, "aguardando", "Abdome total", 180m);
        var (_, at2, _) = await LaudoEstruturadoBancoTestes.CriarAtendimento(dt.AddMinutes(20), "aguardando", "Tireoide", 200m);
        var (_, at3, _) = await LaudoEstruturadoBancoTestes.CriarAtendimento(dt.AddMinutes(40), "laudo", "Tireoide", 200m);

        // Pagamentos no balcão (Pix nos dois primeiros, o terceiro ainda não finalizou)
        var formas = await FormasPagamentoRepositorio.ListarAsync(B, true);
        var f1 = formas[0];
        await PagamentosRepositorio.RegistrarAsync(B, at1, f1.Id, "180");
        await PagamentosRepositorio.RegistrarAsync(B, at2, f1.Id, "200");
        await PagamentosRepositorio.RegistrarAsync(B, at3, f1.Id, "200");

        // O segundo vira convênio
        var conv = $"Convênio {Guid.NewGuid():N}"[..20];
        await Exec("INSERT INTO econ.convenios (nome) VALUES (@n)", ("n", conv));
        await Exec("UPDATE econ.atendimentos SET forma_pagamento = 'convenio', convenio_id = (SELECT id FROM econ.convenios WHERE nome = @n) WHERE id = @id",
                   ("n", conv), ("id", at2));
        await Exec("UPDATE econ.atendimentos SET status = 'finalizado' WHERE id = ANY(@ids)", ("ids", new[] { at1, at2 }));

        var rel = await FinanceiroRepositorio.RelatorioAsync(B, dia, dia);
        Assert.Equal(2, rel.Count);
        Assert.Equal(f1.Nome, rel.Single(l => l.Exames == "Abdome total").Pagamento);
        Assert.Equal(conv, rel.Single(l => l.Exames == "Tireoide").Pagamento);
        Assert.Equal(380m, rel.Sum(l => l.Valor));

        var caixa = await FinanceiroRepositorio.CaixaAsync(B, dia);
        Assert.Equal(380m, caixa.Sum(c => c.Total));   // o pagamento do atendimento em Laudo ainda não entra

        var convs = await FinanceiroRepositorio.ConveniosAsync(B, dia, dia);
        Assert.Equal([(conv, 1L, 200m)], convs.Select(c => (c.Convenio, c.Exames, c.Total)));
        await Assert.ThrowsAsync<RegraNegocioException>(() => FinanceiroRepositorio.RelatorioAsync(B, dia, dia.AddDays(-1)));
    }

    [FatoBanco]
    public async Task Conferencia_mostra_particular_pago_diferente_do_valor()
    {
        var dia = DiaUnico();
        var dt = dia.ToDateTime(new TimeOnly(9, 0));
        var (_, certo, _) = await LaudoEstruturadoBancoTestes.CriarAtendimento(dt, "aguardando", "Abdome total", 160m);
        var (_, menos, _) = await LaudoEstruturadoBancoTestes.CriarAtendimento(dt.AddMinutes(20), "aguardando", "Tireoide", 160m);
        var pix = (await FormasPagamentoRepositorio.ListarAsync(B, true))[0];
        await PagamentosRepositorio.RegistrarAsync(B, certo, pix.Id, "160");
        await PagamentosRepositorio.RegistrarAsync(B, menos, pix.Id, "150");
        await Exec("UPDATE econ.atendimentos SET status = 'finalizado' WHERE id = ANY(@ids)", ("ids", new[] { certo, menos }));

        Assert.Equal(320m, (await FinanceiroRepositorio.ResumoAsync(B, dia, dia)).Receita);
        Assert.Equal(310m, (await FinanceiroRepositorio.CaixaAsync(B, dia)).Sum(c => c.Total));
        var d = Assert.Single(await FinanceiroRepositorio.DiferencasAsync(B, dia, dia));
        Assert.Equal((160m, 150m, 10m), (d.Valor, d.Pago, d.Diferenca));
    }

    [FatoBanco]
    public async Task Despesas_pelo_vencimento_e_trocar_situacao()
    {
        var dia = DiaUnico();
        // Competência num mês, vencimento no seguinte: a tela filtra pelo vencimento
        var id = await DespesasRepositorio.SalvarAsync(B, new DespesaEdicao
        {
            Descricao = "Contador teste", Valor = "600,00", Competencia = dia, Vencimento = dia.AddDays(40), FormaPagamento = "Pix",
        });
        Assert.DoesNotContain(await DespesasRepositorio.ListarAsync(B, dia.AddDays(40), dia.AddDays(40), null, false, porVencimento: false), x => x.Id == id);
        var d = (await DespesasRepositorio.ListarAsync(B, dia.AddDays(40), dia.AddDays(40), null, false, porVencimento: true)).Single(x => x.Id == id);
        Assert.False(d.Paga);

        await DespesasRepositorio.TrocarSituacaoAsync(B, d);
        d = (await DespesasRepositorio.ListarAsync(B, dia.AddDays(40), dia.AddDays(40), null, false, porVencimento: true)).Single(x => x.Id == id);
        Assert.True(d.Paga);
        Assert.Equal(600m, d.Valor);
        Assert.Equal("Pix", d.FormaPagamento);

        await DespesasRepositorio.TrocarSituacaoAsync(B, d);
        d = (await DespesasRepositorio.ListarAsync(B, dia.AddDays(40), dia.AddDays(40), null, false, porVencimento: true)).Single(x => x.Id == id);
        Assert.False(d.Paga);
        Assert.Null(d.PagoEm);
    }

    [Fact]
    public void Pdf_do_relatorio_e_do_caixa()
    {
        var c = new DadosClinica { Nome = "Clínica Exemplo" };
        var linhas = Enumerable.Range(0, 60).Select(i => new LinhaRelatorio(
            new DateOnly(2026, 11, 20 + i % 5), new DateTime(2026, 11, 20 + i % 5, 13, i % 60, 0), $"AT-{i:000000}", "Maria das Graças Silva",
            i % 4 == 0 ? "Abdome total + Tireoide" : "Abdome total", i % 3 == 0 ? "Unimed" : "Pix", 180m, i % 4 == 0 ? 2 : 1)).ToList();
        var pdf = PdfFinanceiro.Gerar(new DocumentoFinanceiro(c, "Relatório de atendimentos", "20/11/2026 a 24/11/2026", linhas));
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));

        var docCaixa = new DocumentoFinanceiro(c, "Fechamento de caixa", "Sexta, 27/11/2026", linhas.Take(6).ToList(),
            [new RecebidoForma("Pix", 3, 540m), new RecebidoForma("Dinheiro", 1, 150m)]);
        var caixa = PdfFinanceiro.Gerar(docCaixa);
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(caixa, 0, 4));

        // Páginas em PNG para conferir o visual (%TEMP%\econcenter-pdf)
        var pasta = Path.Combine(Path.GetTempPath(), "econcenter-pdf");
        Directory.CreateDirectory(pasta);
        var paginas = PdfFinanceiro.Imagens(new DocumentoFinanceiro(c, "Relatório de atendimentos", "20/11/2026 a 24/11/2026", linhas));
        Assert.True(paginas.Count >= 2);
        for (var i = 0; i < paginas.Count; i++) File.WriteAllBytes(Path.Combine(pasta, $"financeiro-{i + 1}.png"), paginas[i]);
        File.WriteAllBytes(Path.Combine(pasta, "caixa-1.png"), PdfFinanceiro.Imagens(docCaixa)[0]);
    }
}
