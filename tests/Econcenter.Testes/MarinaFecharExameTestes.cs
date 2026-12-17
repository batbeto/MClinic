using Econcenter.Core.Dominio;
using Econcenter.Dados;
using Econcenter.Dados.Impressao;
using Econcenter.Dados.Marina;
using Econcenter.Dados.Repositorios;

namespace Econcenter.Testes;

/// <summary>Parte 06 — estados da impressão e nome da impressora sem IP (sem banco).</summary>
public class ImpressaoEstadosTestes
{
    [Theory]
    [InlineData("preparado", "solicitado", true)]
    [InlineData("solicitado", "enviado", true)]
    [InlineData("enviado", "concluido", true)]
    [InlineData("preparado", "enviado", false)]      // não pula etapa
    [InlineData("solicitado", "concluido", false)]   // "impresso" só depois de enviado
    [InlineData("enviado", "falhou", true)]
    [InlineData("concluido", "falhou", false)]       // fechado não volta
    [InlineData("na_fila", "preparado", true)]
    [InlineData("na_fila", "retirado", true)]
    public void Ordem_dos_estados(string de, string para, bool pode) => Assert.Equal(pode, EstadoImpressao.PodeIr(de, para));

    [Fact]
    public void Enviado_nunca_diz_impresso()
    {
        Assert.DoesNotContain("mpresso", EstadoImpressao.Texto("enviado", "HP", null));
        Assert.Contains("confira se saiu", EstadoImpressao.Texto("enviado", "HP", null));
        Assert.Equal("Impresso em HP (confirmado)", EstadoImpressao.Texto("concluido", "HP", null));
        Assert.Equal("Não imprimiu: sem papel", EstadoImpressao.Texto("falhou", "HP", "sem papel"));
    }

    [Theory]
    [InlineData(@"\\SERVIDOR\HP LaserJet", "HP LaserJet (SERVIDOR)")]
    [InlineData(@"\\10.0.0.5\HP", "HP")]
    [InlineData("HP em 192.168.0.20", "HP")]
    [InlineData("Brother (192.168.1.30)", "Brother")]
    [InlineData("IP_192.168.0.9", "Impressora da rede")]
    [InlineData("Microsoft Print to PDF", "Microsoft Print to PDF")]
    public void Nome_da_impressora_nunca_mostra_ip(string windows, string tela) => Assert.Equal(tela, EstadoImpressao.NomeParaMostrar(windows));
}

/// <summary>Parte 06 no banco de teste: revisada perde a marca se mudar, confirmar exame só sem amarelo, imprimir só confirmado.</summary>
[Collection("banco")]
public class MarinaFecharExameTestes
{
    private static BancoEconcenter B => BancoTeste.Banco;
    private static readonly QuemPediu Clique = QuemPediu.PcClique;

    [FatoBanco]
    public async Task Revisada_perde_a_marca_quando_a_estrutura_muda()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        await MarinaRepositorio.RevisarAsync(B, t.Laudo, t.Figado, true, Clique);
        await MarinaRepositorio.RevisarAsync(B, t.Laudo, t.Baco, true, Clique);
        var l = (await LaudoRepositorio.LerAsync(B, t.Laudo))!;
        Assert.Empty(await MarinaRepositorio.ConferirRevisadasAsync(B, l, Clique));      // nada mudou: continuam

        l.Estruturas.Single(e => e.Id == t.Figado).Linhas[1].Impressa = false;            // a Doutora desmarcou uma linha do Fígado
        await LaudoRepositorio.SalvarAsync(B, l);
        l = (await LaudoRepositorio.LerAsync(B, t.Laudo))!;
        Assert.Equal(["Fígado"], await MarinaRepositorio.ConferirRevisadasAsync(B, l, Clique));
        Assert.Equal(["Baço"], (await MarinaRepositorio.RevisadasAsync(B, t.Laudo)).Select(x => x.Nome));
        Assert.Contains(await MarinaRepositorio.HistoricoDetalhadoAsync(B, t.Laudo), h => h.Texto == "Revisão desmarcada: a estrutura mudou");

        await MarinaRepositorio.RevisarAsync(B, t.Laudo, t.Baco, false, Clique);          // desmarcar à mão
        Assert.Empty(await MarinaRepositorio.RevisadasAsync(B, t.Laudo));
    }

    [FatoBanco]
    public async Task Confirmar_exame_so_sem_amarelo_imprimir_so_depois_e_reabrir_registra()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        await MarinaRepositorio.ProporAsync(B, new PropostaMarina { LaudoId = t.Laudo, Tipo = TipoProposta.Tirar, LinhaId = t.LinhasBaco[1], Estrutura = "Baço" }, new QuemPediu("pc", "voz"));
        var l = (await LaudoRepositorio.LerAsync(B, t.Laudo))!;

        await Assert.ThrowsAsync<RegraNegocioException>(() => ImpressaoRepositorio.PrepararAsync(B, t.Laudo, "pdf", null));   // não confirmado
        var ex = await Assert.ThrowsAsync<RegraNegocioException>(() => MarinaRepositorio.FinalizarAsync(B, l, Clique));
        Assert.Contains("amarelo", ex.Message);

        var p = (await MarinaRepositorio.PendentesAsync(B, t.Laudo)).Single();
        await MarinaRepositorio.DecidirAsync(B, t.Laudo, new Dictionary<long, int> { [p.Id] = p.VersaoLinha }, confirmar: false, Clique);
        l = (await LaudoRepositorio.LerAsync(B, t.Laudo))!;
        await MarinaRepositorio.FinalizarAsync(B, l, Clique);

        var id = await ImpressaoRepositorio.PrepararAsync(B, t.Laudo, "impressora", @"\\SERVIDOR\HP");
        var i = (await ImpressaoRepositorio.DoLaudoAsync(B, t.Laudo)).Single();
        Assert.Equal(("preparado", true), (i.Estado, i.Aberta));
        var v = await ImpressaoRepositorio.MudarAsync(B, id, i.VersaoLinha, EstadoImpressao.Solicitado, null, Clique);
        await Assert.ThrowsAsync<RegraNegocioException>(() => ImpressaoRepositorio.MudarAsync(B, id, v, EstadoImpressao.Concluido, null, Clique));   // pula "enviado"
        await Assert.ThrowsAsync<ConflitoEdicaoException>(() => ImpressaoRepositorio.MudarAsync(B, id, v - 1, EstadoImpressao.Enviado, null, Clique));
        v = await ImpressaoRepositorio.MudarAsync(B, id, v, EstadoImpressao.Enviado, null, Clique);
        i = (await ImpressaoRepositorio.DoLaudoAsync(B, t.Laudo)).Single();
        Assert.Equal("Enviado para HP (SERVIDOR) — confira se saiu", i.Situacao);
        await ImpressaoRepositorio.MudarAsync(B, id, v, EstadoImpressao.Concluido, null, Clique);

        l = (await LaudoRepositorio.LerAsync(B, t.Laudo))!;
        await MarinaRepositorio.ReabrirAsync(B, l, podeRetificar: true, "Corrigir o lado do cisto", Clique);
        var acoes = (await MarinaRepositorio.HistoricoDetalhadoAsync(B, t.Laudo)).Select(h => h.Acao).ToList();
        Assert.Equal(["reabrir", "imprimir", "finalizar"], acoes.Take(3));
    }

    [FatoBanco]
    public async Task Folha_impressa_nao_tem_nada_da_Marina()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        await MarinaRepositorio.ProporAsync(B, new PropostaMarina { LaudoId = t.Laudo, Tipo = TipoProposta.Incluir, EstruturaId = t.Figado, Estrutura = "Fígado",
                                                                     Nova = new LinhaNova("SUGESTAO-EM-AMARELO") }, new QuemPediu("pc", "voz"));
        var l = (await LaudoRepositorio.LerAsync(B, t.Laudo))!;
        var texto = l.Montar().TextoFinal();
        Assert.DoesNotContain("SUGESTAO-EM-AMARELO", texto);                              // sugestão pendente não sai
        Assert.DoesNotContain("Linha 1", texto);                                           // números são só da tela
        Assert.Contains("Ecotextura homogênea.", texto);
        Assert.DoesNotMatch(@"(^|\n)\s*\d+\s+[A-ZÁ-Ú]", texto);                            // nenhuma linha começa com número
    }
}
