using Econcenter.Core.Dominio;
using Econcenter.Dados;
using Econcenter.Dados.Marina;
using Econcenter.Dados.Repositorios;

namespace Econcenter.Testes;

/// <summary>
/// Parte 05b — mudar de lugar: só a ordem muda (id, texto, valores e histórico ficam), a linha anda uma casa e para na ponta,
/// a estrutura leva as linhas (e as sugestões delas) e "desfazer" volta a ordem.
/// </summary>
public class MarinaOrdenacaoTestes
{
    private static LaudoEdicao Laudo()
    {
        LinhaLaudoEdicao L(long id, string t) => new() { Id = id, Texto = t, Valores = { ["c1"] = id.ToString() } };
        return new LaudoEdicao
        {
            Id = 7,
            Estruturas =
            [
                new() { Id = 10, Nome = "Fígado", Linhas = [L(100, "A."), L(101, "B."), new() { Id = 102, Texto = "saiu", Removida = true }, L(103, "C.")] },
                new() { Id = 20, Nome = "Baço", Linhas = [L(200, "D.")] },
                new() { Id = 30, Nome = "Rins", Linhas = [L(300, "E."), L(301, "F.")] },
            ],
        };
    }

    private static long[] Ids(EstruturaLaudoEdicao e) => [.. e.Linhas.Where(x => !x.Removida).Select(x => x.Id!.Value)];

    [Fact]
    public void Linha_desce_e_sobe_uma_casa_sem_mudar_id_texto_nem_valores()
    {
        var l = Laudo();
        var f = l.Estruturas[0];
        var a = f.Linhas[0];
        AplicadorMarina.Aplicar(l, AcoesDaDoutora.AndarLinha(l, f, a, +1)!);
        Assert.Equal([101L, 100L, 103L], Ids(f));
        AplicadorMarina.Aplicar(l, AcoesDaDoutora.AndarLinha(l, f, a, +1)!);          // pula a removida
        Assert.Equal([101L, 103L, 100L], Ids(f));
        Assert.Null(AcoesDaDoutora.AndarLinha(l, f, a, +1));                          // já é a última: nada
        Assert.Null(AcoesDaDoutora.AndarLinha(l, f, f.Linhas.First(x => x.Id == 101), -1));    // já é a primeira: nada
        AplicadorMarina.Aplicar(l, AcoesDaDoutora.AndarLinha(l, f, a, -1)!);
        Assert.Equal([101L, 100L, 103L], Ids(f));
        var mesma = f.Linhas.Single(x => x.Id == 100);
        Assert.Same(a, mesma);
        Assert.Equal(("A.", "100"), (mesma.Texto, mesma.Valores["c1"]));
    }

    [Fact]
    public void Primeira_linha_nao_sobe_e_subir_para_o_topo_vai_para_o_comeco()
    {
        var l = Laudo();
        var f = l.Estruturas[0];
        Assert.Null(AcoesDaDoutora.AndarLinha(l, f, f.Linhas[0], -1));
        var p = AcoesDaDoutora.AndarLinha(l, f, f.Linhas[1], -1)!;
        Assert.Equal(("mover", "inicio", (long?)null, "clique"), (p.Tipo, p.Destino, p.RefLinhaId, p.Forma));
    }

    [Fact]
    public void Estrutura_anda_e_leva_as_linhas()
    {
        var l = Laudo();
        var rins = l.Estruturas[2];
        AplicadorMarina.Aplicar(l, AcoesDaDoutora.AndarEstrutura(l, rins, -1)!);
        AplicadorMarina.Aplicar(l, AcoesDaDoutora.AndarEstrutura(l, rins, -1)!);
        Assert.Equal(["Rins", "Fígado", "Baço"], l.Estruturas.Select(e => e.Nome));
        Assert.Equal([300L, 301L], Ids(l.Estruturas[0]));
        Assert.Null(AcoesDaDoutora.AndarEstrutura(l, rins, -1));
        Assert.Equal("inicio", AcoesDaDoutora.AndarEstrutura(l, l.Estruturas[1], -1)!.Destino);
    }

    [Fact]
    public void Trocar_linhas_so_na_mesma_estrutura()
    {
        var l = Laudo();
        var f = l.Estruturas[0];
        AplicadorMarina.Aplicar(l, AcoesDaDoutora.TrocarLinhas(l, f, f.Linhas[0], f.Linhas[3]));
        Assert.Equal([103L, 101L, 100L], Ids(f));
        var ex = Assert.Throws<RegraNegocioException>(() => AcoesDaDoutora.TrocarLinhas(l, f, f.Linhas[0], l.Estruturas[1].Linhas[0]));
        Assert.Contains("mesma estrutura", ex.Message);
    }

    [Fact]
    public void Botao_tira_so_as_sugestoes_de_lugar_do_mesmo_item()
    {
        var l = Laudo();
        var f = l.Estruturas[0];
        var botao = AcoesDaDoutora.AndarLinha(l, f, f.Linhas[0], +1)!;
        Assert.True(AcoesDaDoutora.BotaoSubstitui(new PropostaMarina { Tipo = TipoProposta.Mover, LinhaId = 100 }, botao));
        Assert.True(AcoesDaDoutora.BotaoSubstitui(new PropostaMarina { Tipo = TipoProposta.TrocarPosicao, LinhaId = 100 }, botao));
        Assert.False(AcoesDaDoutora.BotaoSubstitui(new PropostaMarina { Tipo = TipoProposta.Mover, LinhaId = 101 }, botao));
        Assert.False(AcoesDaDoutora.BotaoSubstitui(new PropostaMarina { Tipo = TipoProposta.Trocar, LinhaId = 100 }, botao));   // trocar o texto fica
        var est = AcoesDaDoutora.AndarEstrutura(l, l.Estruturas[1], -1)!;
        Assert.True(AcoesDaDoutora.BotaoSubstitui(new PropostaMarina { Tipo = TipoProposta.TrocarEstruturas, EstruturaId = 20 }, est));
        Assert.False(AcoesDaDoutora.BotaoSubstitui(new PropostaMarina { Tipo = TipoProposta.MoverEstrutura, EstruturaId = 30 }, est));
    }
}

/// <summary>Mudar de lugar no banco de teste: ids iguais, desfazer volta a ordem, estrutura leva linhas e sugestões.</summary>
[Collection("banco")]
public class MarinaOrdenacaoBancoTestes
{
    private static BancoEconcenter B => BancoTeste.Banco;
    private static readonly QuemPediu Clique = QuemPediu.PcClique;

    [FatoBanco]
    public async Task Linha_muda_de_lugar_com_o_mesmo_id_e_desfazer_volta()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        var l = (await LaudoRepositorio.LerAsync(B, t.Laudo))!;
        var antes = l.Estruturas[0].Linhas.Select(x => (x.Id, x.Texto)).ToList();
        await MarinaRepositorio.AplicarDiretoAsync(B, AcoesDaDoutora.AndarLinha(l, l.Estruturas[0], l.Estruturas[0].Linhas[0], +1)!, Clique);

        l = (await LaudoRepositorio.LerAsync(B, t.Laudo))!;
        var depois = l.Estruturas[0].Linhas.Select(x => (x.Id, x.Texto)).ToList();
        Assert.Equal([antes[1], antes[0], antes[2]], depois);                                   // mesmos ids e textos, outra ordem
        Assert.Equal("Mudou de lugar (botão)", (await MarinaRepositorio.HistoricoDetalhadoAsync(B, t.Laudo))[0].AcaoTela);

        await MarinaRepositorio.DesfazerAsync(B, t.Laudo, Clique);
        l = (await LaudoRepositorio.LerAsync(B, t.Laudo))!;
        Assert.Equal(antes, l.Estruturas[0].Linhas.Select(x => (x.Id, x.Texto)).ToList());
    }

    [FatoBanco]
    public async Task Estrutura_leva_as_linhas_e_as_sugestoes_delas()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        await MarinaRepositorio.ProporAsync(B, new PropostaMarina { LaudoId = t.Laudo, Tipo = TipoProposta.Tirar, LinhaId = t.LinhasBaco[1], Estrutura = "Baço" },
                                            new QuemPediu("pc", "voz"));
        var l = (await LaudoRepositorio.LerAsync(B, t.Laudo))!;
        var baco = l.Estruturas.Single(e => e.Nome == "Baço");
        await MarinaRepositorio.AplicarDiretoAsync(B, AcoesDaDoutora.AndarEstrutura(l, baco, -1)!, Clique);

        l = (await LaudoRepositorio.LerAsync(B, t.Laudo))!;
        Assert.Equal(["Baço", "Fígado"], l.Estruturas.Select(e => e.Nome));
        Assert.Equal(t.LinhasBaco, l.Estruturas[0].Linhas.Select(x => x.Id!.Value));            // as linhas foram junto, mesmos ids
        var tela = TelaMarina.Montar(l, await MarinaRepositorio.PendentesAsync(B, t.Laudo));
        var cartao = Assert.Single(tela.Cartoes);                                               // a sugestão continua em amarelo
        Assert.Equal((LugarCartao.Linha, t.LinhasBaco[1], 2), (cartao.Lugar, cartao.LinhaId!.Value, cartao.Numero));   // e agora é a linha 2
    }
}
