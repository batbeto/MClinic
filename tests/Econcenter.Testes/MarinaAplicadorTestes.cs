using Econcenter.Core.Dominio;
using Econcenter.Dados.Marina;
using Econcenter.Dados.Repositorios;

namespace Econcenter.Testes;

/// <summary>
/// Regras do AplicadorMarina e da tradução número → id (sem banco). Casos portados de docs/marina/testes/especificacao.js
/// (seções de sugestões, mudar de lugar, conclusão) e da Esp. técnica §11–§12.
/// </summary>
public class MarinaAplicadorTestes
{
    /// <summary>Fígado (ids 10, 11, 12) e Baço (ids 20, 21); estruturas 1 e 2.</summary>
    private static LaudoEdicao Laudo()
    {
        LinhaLaudoEdicao L(long id, string t) => new() { Id = id, Texto = t };
        return new LaudoEdicao
        {
            Id = 1, Conclusao = "Exame normal.",
            Estruturas =
            [
                new() { Id = 1, Nome = "Fígado", Linhas = [L(10, "Fígado normal."), L(11, "Ecotextura homogênea."), L(12, "Sem lesões.")] },
                new() { Id = 2, Nome = "Baço", Linhas = [L(20, "Baço normal."), L(21, "Ecotextura preservada.")] },
            ],
        };
    }

    private static long?[] Ids(LaudoEdicao l, int est) => [.. l.Estruturas[est].Linhas.Where(x => !x.Removida).Select(x => x.Id)];

    [Fact]
    public void Numero_da_tela_vira_id_e_pula_as_linhas_tiradas()
    {
        var l = Laudo();
        Assert.Equal(20, PosicoesLaudo.Linha(l, 4)!.Linha.Id);
        l.Estruturas[0].Linhas[1].Removida = true;
        Assert.Equal(20, PosicoesLaudo.Linha(l, 3)!.Linha.Id);
        Assert.Null(PosicoesLaudo.Linha(l, 5));
        Assert.Equal("Baço", PosicoesLaudo.Estrutura(l, 2)!.Nome);
        Assert.Equal(3, PosicoesLaudo.NumeroDaLinha(l, 20));
    }

    [Fact]
    public void Mudar_de_lugar_muda_o_numero_nunca_o_id()
    {
        var l = Laudo();
        AplicadorMarina.Aplicar(l, new PropostaMarina { Tipo = TipoProposta.Mover, EstruturaId = 1, LinhaId = 10, Destino = "apos", RefLinhaId = 12 });
        Assert.Equal(new long?[] { 11, 12, 10 }, Ids(l, 0));
        Assert.Equal(3, PosicoesLaudo.NumeroDaLinha(l, 10));
        Assert.Equal("Fígado normal.", l.Estruturas[0].Linhas[2].Texto);   // o texto vai junto
        AplicadorMarina.Aplicar(l, new PropostaMarina { Tipo = TipoProposta.Mover, LinhaId = 10, Destino = "inicio" });
        Assert.Equal(new long?[] { 10, 11, 12 }, Ids(l, 0));
        AplicadorMarina.Aplicar(l, new PropostaMarina { Tipo = TipoProposta.Mover, LinhaId = 12, Destino = "antes", RefLinhaId = 11 });
        Assert.Equal(new long?[] { 10, 12, 11 }, Ids(l, 0));
    }

    [Fact]
    public void Trocar_de_lugar_so_dentro_da_mesma_estrutura()
    {
        var l = Laudo();
        AplicadorMarina.Aplicar(l, new PropostaMarina { Tipo = TipoProposta.TrocarPosicao, LinhaId = 10, RefLinhaId = 12 });
        Assert.Equal(new long?[] { 12, 11, 10 }, Ids(l, 0));
        Assert.Throws<RegraNegocioException>(() =>
            AplicadorMarina.Aplicar(l, new PropostaMarina { Tipo = TipoProposta.TrocarPosicao, LinhaId = 10, RefLinhaId = 20 }));
    }

    [Fact]
    public void Estruturas_mudam_de_lugar_com_todas_as_linhas_e_voltam_a_ordem()
    {
        var l = Laudo();
        AplicadorMarina.Aplicar(l, new PropostaMarina { Tipo = TipoProposta.MoverEstrutura, EstruturaId = 2, Destino = "inicio" });
        Assert.Equal(["Baço", "Fígado"], l.Estruturas.Select(e => e.Nome));
        Assert.Equal(new long?[] { 20, 21 }, Ids(l, 0));
        AplicadorMarina.Aplicar(l, new PropostaMarina { Tipo = TipoProposta.OrdenarEstruturas, Ordem = [1, 2] });
        Assert.Equal(["Fígado", "Baço"], l.Estruturas.Select(e => e.Nome));
        AplicadorMarina.Aplicar(l, new PropostaMarina { Tipo = TipoProposta.TrocarEstruturas, EstruturaId = 1, RefEstruturaId = 2 });
        Assert.Equal(["Baço", "Fígado"], l.Estruturas.Select(e => e.Nome));
    }

    [Fact]
    public void Incluir_trocar_e_tirar_linha()
    {
        var l = Laudo();
        AplicadorMarina.Aplicar(l, new PropostaMarina { Tipo = TipoProposta.Incluir, EstruturaId = 1, RefLinhaId = 10, Nova = new LinhaNova("Vesícula ok.") });
        Assert.Equal("Vesícula ok.", l.Estruturas[0].Linhas[1].Texto);
        Assert.Null(l.Estruturas[0].Linhas[1].Id);   // id nasce ao gravar

        AplicadorMarina.Aplicar(l, new PropostaMarina { Tipo = TipoProposta.Trocar, LinhaId = 11, Nova = new LinhaNova("Esteatose {c1}.", null,
            new Dictionary<string, string?> { ["c1"] = "leve" }) });
        var trocada = l.Estruturas[0].Linhas.Single(x => x.Id == 11);
        Assert.Equal("Esteatose {c1}.", trocada.Texto);
        Assert.Equal("leve", trocada.Valores["c1"]);

        AplicadorMarina.Aplicar(l, new PropostaMarina { Tipo = TipoProposta.Tirar, LinhaId = 12 });
        Assert.True(l.Estruturas[0].Linhas.Single(x => x.Id == 12).Removida);   // tirada, nunca apagada
        Assert.Throws<RegraNegocioException>(() => AplicadorMarina.Aplicar(l, new PropostaMarina { Tipo = TipoProposta.Tirar, LinhaId = 12 }));
    }

    [Fact]
    public void Incluir_numa_estrutura_que_nao_existe_cria_a_estrutura()
    {
        var l = Laudo();
        var e = AplicadorMarina.Aplicar(l, new PropostaMarina { Tipo = TipoProposta.Incluir, Estrutura = "Rins", Nova = new LinhaNova("Rins normais.") });
        Assert.Equal("Rins", e!.Nome);
        Assert.True(e.Adicional);
        Assert.Equal(3, l.Estruturas.Count);
    }

    [Fact]
    public void Estrutura_nova_no_comeco_ou_depois_de_outra()
    {
        var l = Laudo();
        AplicadorMarina.Aplicar(l, new PropostaMarina { Tipo = TipoProposta.IncluirEstrutura, Estrutura = "Pâncreas", RefEstruturaId = 1 });
        Assert.Equal(["Fígado", "Pâncreas", "Baço"], l.Estruturas.Select(e => e.Nome));
        AplicadorMarina.Aplicar(l, new PropostaMarina { Tipo = TipoProposta.IncluirEstrutura, Estrutura = "Rins", PosicaoApos = "inicio", Nova = new LinhaNova("Rins ok.") });
        Assert.Equal("Rins", l.Estruturas[0].Nome);
        Assert.Single(l.Estruturas[0].Linhas);
        AplicadorMarina.Aplicar(l, new PropostaMarina { Tipo = TipoProposta.TirarEstrutura, Estrutura = "Pâncreas" });
        Assert.True(l.Estruturas.Single(e => e.Nome == "Pâncreas").Removida);
    }

    [Fact]
    public void Normal_troca_as_linhas_da_estrutura_pelo_modelo()
    {
        var l = Laudo();
        AplicadorMarina.Aplicar(l, new PropostaMarina { Tipo = TipoProposta.Normal, EstruturaId = 2, Linhas = [new LinhaNova("Baço de dimensões normais.")] });
        Assert.Equal(["Baço de dimensões normais."], l.Estruturas[1].Linhas.Where(x => !x.Removida).Select(x => x.Texto));
        Assert.Equal(2, l.Estruturas[1].Linhas.Count(x => x.Removida));
    }

    [Fact]
    public void Conclusao_trocar_ou_acrescentar()
    {
        var l = Laudo();
        AplicadorMarina.Aplicar(l, new PropostaMarina { Tipo = TipoProposta.Conclusao, Modo = "acrescentar", Nova = new LinhaNova("Esteatose leve.") });
        Assert.Equal("Exame normal.\nEsteatose leve.", l.Conclusao);
        AplicadorMarina.Aplicar(l, new PropostaMarina { Tipo = TipoProposta.Conclusao, Modo = "trocar", Nova = new LinhaNova("Esteatose hepática.") });
        Assert.Equal("Esteatose hepática.", l.Conclusao);
    }

    [Fact]
    public void Texto_com_campos_vai_e_volta_em_json()
    {
        var n = new LinhaNova("Mede {c1} cm.", null, new Dictionary<string, string?> { ["c1"] = "12,5" });
        var volta = LinhaNova.DeJson(n.ParaJson())!;
        Assert.Equal("Mede {c1} cm.", volta.Texto);
        Assert.Equal("12,5", volta.Valores!["c1"]);
        Assert.Single(LinhaNova.ListaDeJson(LinhaNova.ListaParaJson([n]))!);
    }

    [Fact]
    public void Mudar_de_lugar_sem_destino_e_recusado()
    {
        Assert.Throws<RegraNegocioException>(() => AplicadorMarina.Aplicar(Laudo(), new PropostaMarina { Tipo = TipoProposta.Mover, LinhaId = 10 }));
    }
}
