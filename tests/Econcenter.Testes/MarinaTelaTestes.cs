using Econcenter.Dados;
using Econcenter.Dados.Marina;
using Econcenter.Dados.Repositorios;

namespace Econcenter.Testes;

/// <summary>
/// Parte 04 — o que a tela Laudos mostra da Marina: números discretos, cartões amarelos (com o número da linha, o que muda,
/// de onde veio), linhas riscadas, verdes depois de confirmar e o histórico com quem/quando/onde/antes/depois.
/// </summary>
public class MarinaTelaTestes
{
    private static LaudoEdicao Laudo()
    {
        LinhaLaudoEdicao L(long id, string t) => new() { Id = id, Texto = t };
        return new LaudoEdicao
        {
            Id = 7, Conclusao = "Exame normal.",
            Estruturas =
            [
                new() { Id = 10, EstruturaId = 900, Nome = "Fígado", Linhas = [L(100, "Fígado normal."), L(101, "Ecotextura homogênea."), L(102, "Sem lesões focais.")] },
                new() { Id = 15, Nome = "Rins", Removida = true, Linhas = [L(150, "Rins normais.")] },
                new() { Id = 20, Nome = "Baço", Linhas = [L(200, "Baço normal."), L(201, "Ecotextura preservada.")] },
            ],
        };
    }

    private static PropostaMarina P(long id, string tipo, string? est = null, long? estId = null, long? linha = null, string? nova = null) =>
        new() { Id = id, LaudoId = 7, Tipo = tipo, Estrutura = est, EstruturaId = estId, LinhaId = linha, Nova = nova is null ? null : new LinhaNova(nova), Forma = "voz" };

    [Fact]
    public void Numeros_das_estruturas_e_linhas_seguem_a_tela_e_pulam_as_tiradas()
    {
        var t = TelaMarina.Montar(Laudo(), []);
        Assert.Equal((1, 2), (t.Estrutura(10)!.Value, t.Estrutura(20)!.Value));     // Rins está tirada: Baço é a 2
        Assert.Equal([1, 2, 3, 4, 5], new long[] { 100, 101, 102, 200, 201 }.Select(id => t.Linha(id)!.Value));
        Assert.Null(t.Linha(150));
        Assert.Equal(0, t.Pendentes);
    }

    [Fact]
    public void Cartao_tem_o_numero_da_linha_que_muda_e_a_linha_fica_riscada()
    {
        var t = TelaMarina.Montar(Laudo(), [P(1, TipoProposta.Trocar, "Fígado", 10, 101, "Esteatose leve."), P(2, TipoProposta.Tirar, "Baço", 20, 201)]);
        var troca = t.Cartoes[0];
        Assert.Equal(("Linha 2", "Trocar por:", "Esteatose leve.", LugarCartao.Linha, 101L), (troca.Rotulo, troca.Descricao, troca.Texto, troca.Lugar, troca.LinhaId!.Value));
        Assert.Equal("no PC · por voz", troca.Origem);
        Assert.True(troca.PodeEditar);
        var tira = t.Cartoes[1];
        Assert.Equal(("Linha 5", "Tirar esta linha", "Ecotextura preservada."), (tira.Rotulo, tira.Descricao, tira.Texto));
        Assert.False(tira.PodeEditar);
        Assert.Equal([101L, 201L], t.Riscadas.OrderBy(x => x));
        Assert.Single(t.DaLinha(101));
    }

    [Fact]
    public void Texto_novo_ganha_o_proximo_numero_livre_e_vai_para_o_lugar_certo()
    {
        var l = Laudo();
        var t = TelaMarina.Montar(l,
        [
            P(1, TipoProposta.Incluir, "Fígado", 10, nova: "Cisto simples.") with { RefLinhaId = 102, Destino = "apos" },
            P(2, TipoProposta.Incluir, "Baço", 20, nova: "Baço acessório.") with { Origem = "celular" },
            P(3, TipoProposta.Conclusao, nova: "Esteatose.") with { Modo = "acrescentar" },
            P(4, TipoProposta.IncluirEstrutura, "Vesícula"),
            P(5, TipoProposta.TirarEstrutura, "Baço", 20),
        ]);
        Assert.Equal([6, 7, 8, 9, 10], t.Cartoes.Select(c => c.Numero));            // 5 linhas no laudo → 6, 7, 8…
        Assert.Equal((LugarCartao.Linha, 102L, "Incluir em Fígado (depois da linha 3):"), (t.Cartoes[0].Lugar, t.Cartoes[0].LinhaId!.Value, t.Cartoes[0].Descricao));
        Assert.Equal((LugarCartao.Estrutura, 20L, "pelo celular · por voz"), (t.Cartoes[1].Lugar, t.Cartoes[1].EstruturaId!.Value, t.Cartoes[1].Origem));
        Assert.Equal((LugarCartao.Conclusao, "Acrescentar na conclusão:"), (t.DaConclusao.Single().Lugar, t.DaConclusao.Single().Descricao));
        Assert.Equal("Incluir a estrutura Vesícula no fim do laudo", t.Gerais.Single().Descricao);
        Assert.Equal([20L], t.EstruturasQueSaem);
        Assert.Equal(2, t.DaEstrutura(20).Count());
    }

    [Fact]
    public void Confirmar_e_ensinar_so_para_texto_novo_numa_estrutura_do_catalogo()
    {
        var t = TelaMarina.Montar(Laudo(),
        [
            P(1, TipoProposta.Incluir, "Fígado", 10, nova: "Pequeno cisto de 0,8 cm.") with { TextoNovo = true },
            P(2, TipoProposta.Incluir, "Fígado", 10, nova: "Frase da biblioteca."),
            P(3, TipoProposta.Incluir, "Baço", 20, nova: "Texto novo no Baço.") with { TextoNovo = true },   // Baço sem estrutura do catálogo
        ]);
        Assert.Equal([true, false, false], t.Cartoes.Select(c => c.PodeEnsinar));
    }

    [Fact]
    public void Mudar_de_lugar_diz_para_onde()
    {
        var t = TelaMarina.Montar(Laudo(),
        [
            P(1, TipoProposta.Mover, "Fígado", 10, 100) with { Destino = "apos", RefLinhaId = 102 },
            P(2, TipoProposta.MoverEstrutura, "Baço", 20) with { Destino = "inicio" },
            P(3, TipoProposta.TrocarPosicao, "Fígado", 10, 100) with { RefLinhaId = 101 },
        ]);
        Assert.Equal("Mudar de lugar para depois da linha 3:", t.Cartoes[0].Descricao);
        Assert.Equal(1, t.Cartoes[0].Numero);
        Assert.Equal("Mudar Baço de lugar para o começo", t.Cartoes[1].Descricao);
        Assert.Equal(("Trocar de lugar com a linha 2:", "Fígado normal. ⇄ Ecotextura homogênea."), (t.Cartoes[2].Descricao, t.Cartoes[2].Texto));
        Assert.Empty(t.Riscadas);                                                    // mudar de lugar não risca
    }

    [Fact]
    public void Linhas_que_entraram_ou_mudaram_ficam_verdes()
    {
        var antes = Laudo();
        var depois = Laudo();
        depois.Estruturas[0].Linhas[1].Texto = "Esteatose leve.";
        depois.Estruturas[0].Linhas.Add(new LinhaLaudoEdicao { Id = 103, Texto = "Cisto." });
        depois.Estruturas[2].Linhas[0].Valores["c1"] = "11";
        depois.Estruturas[2].Linhas[1].Removida = true;
        Assert.Equal([101L, 103L, 200L], TelaMarina.LinhasQueMudaram(antes, depois).OrderBy(x => x));
    }
}

/// <summary>Histórico da tela no banco de teste: quem, onde, como, antes e depois.</summary>
[Collection("banco")]
public class MarinaHistoricoTelaTestes
{
    private static BancoEconcenter B => BancoTeste.Banco;

    [FatoBanco]
    public async Task Historico_mostra_quem_onde_antes_e_depois_mais_novo_primeiro()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        await MarinaRepositorio.ProporAsync(B, new PropostaMarina { LaudoId = t.Laudo, Tipo = TipoProposta.Trocar, Estrutura = "Fígado", LinhaId = t.LinhasFigado[1],
                                                                     Nova = new LinhaNova("Esteatose leve.") }, new QuemPediu("celular", "voz"));
        var pend = (await MarinaRepositorio.PendentesAsync(B, t.Laudo)).Single();
        await MarinaRepositorio.DecidirAsync(B, t.Laudo, new Dictionary<long, int> { [pend.Id] = pend.VersaoLinha }, confirmar: true, QuemPediu.PcClique);

        var h = await MarinaRepositorio.HistoricoDetalhadoAsync(B, t.Laudo);
        Assert.Equal(["confirmar", "propor"], h.Select(x => x.Acao));
        Assert.Equal(("Confirmou", "PC · botão"), (h[0].AcaoTela, h[0].OndeTela));
        Assert.Equal("celular · voz", h[1].OndeTela);
        Assert.Equal("Esteatose leve.", h[0].Depois);
        Assert.False(string.IsNullOrWhiteSpace(h[0].Quem));                         // o nome de quem decidiu
        Assert.NotNull(h[1].Antes);
    }
}
