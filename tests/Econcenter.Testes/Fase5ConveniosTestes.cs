using System.Xml.Linq;
using Econcenter.Core.Dominio;
using Econcenter.Dados;
using Econcenter.Dados.Repositorios;
using Econcenter.Dados.Tiss;
using Npgsql;

namespace Econcenter.Testes;

/// <summary>Fase 5: convênios, guias que nascem da Agenda (V008), lotes, glosas e XML TISS.</summary>
[Collection("banco")]
public class Fase5ConveniosTestes
{
    private static BancoEconcenter B => BancoTeste.Banco;
    private static string Unico(string p) => $"{p} {Guid.NewGuid():N}"[..(p.Length + 9)];
    private static string TelefoneUnico() => "84" + Random.Shared.NextInt64(900_000_000, 999_999_999);

    private static async Task<long> ExameId(string nome)
    {
        await using var con = await B.AbrirAsync();
        await using var c = new NpgsqlCommand("SELECT id FROM econ.exames WHERE nome = @n AND ativo ORDER BY id LIMIT 1", con);
        c.Parameters.AddWithValue("n", nome);
        return (long)(await c.ExecuteScalarAsync())!;
    }

    private static async Task<long> NovoConvenio(bool exigeSenha) => await ConveniosRepositorio.SalvarAsync(B, new ConvenioEdicao
    {
        Nome = Unico("Convênio"), RegistroAns = "123456", CodigoPrestador = "PREST-77", ExigeSenha = exigeSenha, Prazo = "30",
    });

    private static Task<ResultadoMarcacao> Marcar(long convenio, string? senha, params string[] exames) => Task.WhenAll(exames.Select(ExameId))
        .ContinueWith(t => AgendaRepositorio.MarcarAsync(B, new MarcacaoEdicao
        {
            PacienteNovo = true, NovoNome = Unico("Paciente"), NovoTelefone = TelefoneUnico(), DataHora = DateTime.Now,
            Exames = [.. t.Result.Select(id => new ExameEscolhido(id))], FormaPagamento = "convenio", ConvenioId = convenio,
            Carteirinha = "0 123 4567 8901", SenhaAutorizacao = senha,
        })).Unwrap();

    private static async Task<List<GuiaLista>> GuiasDo(long atendimento, long convenio) =>
        (await GuiasRepositorio.ListarAsync(B, null, convenio)).Where(g => g.AtendimentoId == atendimento).ToList();

    private static async Task Exec(string sql, params (string, object?)[] p)
    {
        await using var con = await B.AbrirAsync();
        await using var c = new NpgsqlCommand(sql, con);
        foreach (var (n, v) in p) c.Parameters.AddWithValue(n, v ?? DBNull.Value);
        await c.ExecuteNonQueryAsync();
    }

    [FatoBanco]
    public async Task Convenio_e_tabela_de_precos()
    {
        await Assert.ThrowsAsync<RegraNegocioException>(() => ConveniosRepositorio.SalvarAsync(B, new ConvenioEdicao { Nome = "X", RegistroAns = "12" }));
        var cv = await NovoConvenio(true);
        var lido = (await ConveniosRepositorio.ListarAsync(B, false)).Single(c => c.Id == cv);
        Assert.Equal(("123456", 30, "xml_portal"), (lido.RegistroAns, lido.PrazoDias!.Value, lido.FormaEnvio));

        var abdome = await ExameId("Abdome total");
        await ConveniosRepositorio.SalvarPrecoAsync(B, cv, abdome, "40901122", "140,00");
        await ConveniosRepositorio.SalvarPrecoAsync(B, cv, abdome, "40901122", "145,50");   // atualiza, não duplica
        var p = (await ConveniosRepositorio.PrecosAsync(B, cv)).Single(x => x.ExameId == abdome);
        Assert.Equal((145.50m, "40901122"), (p.Valor!.Value, p.Tuss));
        await Assert.ThrowsAsync<RegraNegocioException>(() => ConveniosRepositorio.SalvarPrecoAsync(B, cv, abdome, "123", "10"));

        // A Agenda usa o preço do convênio
        var m = await Marcar(cv, "S1", "Abdome total");
        Assert.Equal(145.50m, (await AgendaRepositorio.ObterAsync(B, m.AtendimentoId))!.Total);

        await ConveniosRepositorio.SalvarPrecoAsync(B, cv, abdome, null, "");   // tira da tabela
        Assert.Null((await ConveniosRepositorio.PrecosAsync(B, cv)).Single(x => x.ExameId == abdome).Valor);
    }

    [FatoBanco]
    public async Task Guias_nascem_da_agenda_e_acompanham_o_atendimento()
    {
        var cv = await NovoConvenio(exigeSenha: true);
        var m = await Marcar(cv, null, "Abdome total", "Tireoide");
        var guias = await GuiasDo(m.AtendimentoId, cv);
        Assert.Equal(2, guias.Count);
        Assert.All(guias, g => Assert.Equal(StatusGuia.Pendente, g.Status));   // exige senha e ainda não tem
        Assert.All(guias, g => Assert.Equal("0 123 4567 8901", g.Carteirinha));

        // Registrar senha numa; a outra ganha senha pela Agenda (atendimento)
        var g1 = guias[0];
        await GuiasRepositorio.RegistrarSenhaAsync(B, g1.Id, g1.VersaoLinha, "884120");
        await Exec("UPDATE econ.atendimentos SET senha_autorizacao = 'S-99' WHERE id = @id", ("id", m.AtendimentoId));
        guias = await GuiasDo(m.AtendimentoId, cv);
        Assert.All(guias, g => Assert.Equal(StatusGuia.Autorizada, g.Status));

        // Cancelou → guias saem; desfez → voltam
        var at = (await AgendaRepositorio.ObterAsync(B, m.AtendimentoId))!;
        var (v, anterior) = await AgendaRepositorio.CancelarAsync(B, at.Id, at.VersaoLinha);
        Assert.Empty(await GuiasDo(m.AtendimentoId, cv));
        await AgendaRepositorio.DesfazerCancelamentoAsync(B, at.Id, v, anterior);
        Assert.Equal(2, (await GuiasDo(m.AtendimentoId, cv)).Count);

        // Finalizou → realizada
        await Exec("UPDATE econ.atendimentos SET status = 'finalizado' WHERE id = @id", ("id", m.AtendimentoId));
        Assert.All(await GuiasDo(m.AtendimentoId, cv), g => Assert.Equal(StatusGuia.Realizada, g.Status));
    }

    [FatoBanco]
    public async Task Lote_envio_glosa_recurso_e_xml()
    {
        var cv = await NovoConvenio(exigeSenha: false);
        await ConveniosRepositorio.SalvarPrecoAsync(B, cv, await ExameId("Abdome total"), "40901122", "140");
        await ConveniosRepositorio.SalvarPrecoAsync(B, cv, await ExameId("Tireoide"), "40901220", "130");
        var m = await Marcar(cv, null, "Abdome total", "Tireoide");
        var guias = await GuiasDo(m.AtendimentoId, cv);
        Assert.All(guias, g => Assert.Equal(StatusGuia.Autorizada, g.Status));   // não exige senha

        // Só guia realizada entra no lote
        await Assert.ThrowsAsync<RegraNegocioException>(() => GuiasRepositorio.PorNoLoteAsync(B, guias[0].Id, guias[0].VersaoLinha));
        foreach (var g in guias) await GuiasRepositorio.MarcarRealizadaAsync(B, g.Id, g.VersaoLinha);
        guias = await GuiasDo(m.AtendimentoId, cv);
        var lote1 = await GuiasRepositorio.PorNoLoteAsync(B, guias[0].Id, guias[0].VersaoLinha);
        var lote2 = await GuiasRepositorio.PorNoLoteAsync(B, guias[1].Id, guias[1].VersaoLinha);
        Assert.Equal(lote1, lote2);   // mesmo convênio e mês → mesmo lote
        var lote = (await LotesRepositorio.ListarAsync(B, cv)).Single();
        Assert.Equal((StatusLote.Aberto, 2, 270m), (lote.Status, lote.Guias, lote.ValorTotal));

        // XML TISS: tem as duas guias, o TUSS e o hash MD5 no epílogo
        var dados = await XmlTiss.CarregarAsync(B, lote.Id);
        Assert.Empty(XmlTiss.Pendencias(dados));
        var xml = XDocument.Parse(System.Text.Encoding.Latin1.GetString(XmlTiss.Gerar(dados, new DateTime(2026, 11, 27, 10, 0, 0))));
        Assert.Equal(2, xml.Descendants(XmlTiss.Ans + "guiaSP-SADT").Count());
        Assert.Contains(xml.Descendants(XmlTiss.Ans + "codigoProcedimento"), e => e.Value == "40901122");
        Assert.Equal(32, xml.Descendants(XmlTiss.Ans + "hash").Single().Value.Length);
        Assert.Equal("123456", xml.Descendants(XmlTiss.Ans + "registroANS").First().Value);

        // Enviar (com protocolo) → guias enviadas; desfazer volta
        await Assert.ThrowsAsync<RegraNegocioException>(() => LotesRepositorio.EnviarAsync(B, lote.Id, lote.VersaoLinha, " "));
        await LotesRepositorio.EnviarAsync(B, lote.Id, lote.VersaoLinha, "884512");
        Assert.All(await GuiasDo(m.AtendimentoId, cv), g => Assert.Equal(StatusGuia.Enviada, g.Status));

        // Retorno: uma paga, outra com glosa parcial → lote "pago com glosa"
        guias = await GuiasDo(m.AtendimentoId, cv);
        var abd = guias.Single(g => g.Tuss == "40901122");
        var tir = guias.Single(g => g.Tuss == "40901220");
        await GuiasRepositorio.RegistrarPagaAsync(B, abd.Id, abd.VersaoLinha);
        Assert.Equal(StatusLote.Enviado, (await LotesRepositorio.ListarAsync(B, cv)).Single().Status);   // falta retorno
        await GuiasRepositorio.RegistrarGlosaAsync(B, tir.Id, tir.VersaoLinha, "30", "senha de autorização vencida");
        lote = (await LotesRepositorio.ListarAsync(B, cv)).Single();
        Assert.Equal((StatusLote.PagoParcial, 240m, 30m), (lote.Status, lote.ValorPago, lote.ValorGlosado));

        // Recurso da glosa → lote volta a esperar; operadora paga → lote pago
        tir = (await GuiasDo(m.AtendimentoId, cv)).Single(g => g.Id == tir.Id);
        Assert.Contains(await GuiasRepositorio.ListarAsync(B, "glosas", cv), g => g.Id == tir.Id);
        await GuiasRepositorio.RecursoAsync(B, tir.Id, tir.VersaoLinha, "senha válida na data do exame");
        Assert.Equal(StatusLote.Enviado, (await LotesRepositorio.ListarAsync(B, cv)).Single().Status);
        var antes = (await GuiasDo(m.AtendimentoId, cv)).Single(g => g.Id == tir.Id);
        await GuiasRepositorio.RegistrarPagaAsync(B, antes.Id, antes.VersaoLinha);
        lote = (await LotesRepositorio.ListarAsync(B, cv)).Single();
        Assert.Equal((StatusLote.Pago, 270m), (lote.Status, lote.ValorPago));

        // Desfazer do "Paga" volta a guia para recurso e o lote para enviado
        await GuiasRepositorio.VoltarAsync(B, antes);
        Assert.Equal(StatusGuia.Recurso, (await GuiasDo(m.AtendimentoId, cv)).Single(g => g.Id == tir.Id).Status);
        Assert.Equal(StatusLote.Enviado, (await LotesRepositorio.ListarAsync(B, cv)).Single().Status);

        // Guia enviada não é mais mexida pela Agenda (cancelar não tira do lote)
        await Exec("UPDATE econ.atendimentos SET status = 'cancelado' WHERE id = @id", ("id", m.AtendimentoId));
        Assert.Equal(2, (await GuiasDo(m.AtendimentoId, cv)).Count);
    }

    [Fact]
    public void Xml_aponta_o_que_falta_no_cadastro()
    {
        var l = new LoteTiss("LT-000001", 1, "Unimed", null, null, "4.01.00", null, "Clínica",
            [new GuiaTiss("GP-000001", null, null, null, null, DateTime.Now, null, null, null, null, "Abdome total", 140m)]);
        var p = XmlTiss.Pendencias(l);
        Assert.Contains(p, x => x.Contains("registro ANS"));
        Assert.Contains(p, x => x.Contains("carteirinha"));
        Assert.Contains(p, x => x.Contains("TUSS"));
        Assert.Throws<RegraNegocioException>(() => XmlTiss.Gerar(l, DateTime.Now));
        Assert.Equal("Aguardando autorização", StatusGuia.Rotulo(StatusGuia.Pendente));
        Assert.Equal("novembro/2026", Competencia.Rotulo(new DateOnly(2026, 11, 1)));
    }
}
