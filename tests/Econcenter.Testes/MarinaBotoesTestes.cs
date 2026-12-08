using Econcenter.Core.Dominio;
using Econcenter.Core.Laudo;
using Econcenter.Dados;
using Econcenter.Dados.Marina;
using Econcenter.Dados.Repositorios;

namespace Econcenter.Testes;

/// <summary>
/// Parte 05 — botões da Doutora (+ ✎ × nas linhas, + e + Estrutura nas estruturas, + e ✎ na conclusão): viram uma
/// sugestão que entra direto, com histórico "clique" e a foto de antes; "desfazer" volta.
/// </summary>
public class MarinaBotoesTestes
{
    private static LaudoEdicao Laudo()
    {
        LinhaLaudoEdicao L(long id, string t) => new() { Id = id, Texto = t };
        return new LaudoEdicao
        {
            Id = 7, Conclusao = "Exame ultrassonográfico dentro dos limites da normalidade.",
            Estruturas =
            [
                new() { Id = 10, Nome = "Fígado", Linhas = [L(100, "Fígado normal."), L(101, "Ecotextura homogênea.")] },
                new() { Id = 20, Nome = "Baço", Linhas = [L(200, "Baço normal.")] },
            ],
        };
    }

    private static string[] Textos(LaudoEdicao l, int e) => [.. l.Estruturas.Where(x => !x.Removida).ElementAt(e).Linhas.Where(x => !x.Removida).Select(x => x.Texto)];

    [Fact]
    public void Mais_na_linha_entra_logo_depois_e_mais_da_estrutura_entra_no_fim()
    {
        var l = Laudo();
        var f = l.Estruturas[0];
        AplicadorMarina.Aplicar(l, AcoesDaDoutora.IncluirDepois(l, f, f.Linhas[0], AcoesDaDoutora.Digitado("  Cisto   simples. ")));
        AplicadorMarina.Aplicar(l, AcoesDaDoutora.IncluirNoFim(l, f, new LinhaNova("Vias biliares normais.")));
        Assert.Equal(["Fígado normal.", "Cisto simples.", "Ecotextura homogênea.", "Vias biliares normais."], Textos(l, 0));
    }

    [Fact]
    public void Lapis_troca_o_texto_e_x_tira_a_linha()
    {
        var l = Laudo();
        var f = l.Estruturas[0];
        var p = AcoesDaDoutora.Editar(l, f, f.Linhas[1], new LinhaNova("Esteatose leve."));
        Assert.Equal(("trocar", 101L, "Ecotextura homogênea.", "clique", "(botão)"), (p.Tipo, p.LinhaId!.Value, p.AlvoTexto, p.Forma, p.Falado));
        Assert.True(p.DoBotao);
        AplicadorMarina.Aplicar(l, p);
        AplicadorMarina.Aplicar(l, AcoesDaDoutora.Tirar(l, l.Estruturas[1], l.Estruturas[1].Linhas[0]));
        Assert.Equal(["Fígado normal.", "Esteatose leve."], Textos(l, 0));
        Assert.Empty(Textos(l, 1));
    }

    [Fact]
    public void Frase_do_banco_vem_com_os_campos_e_as_escolhas_no_padrao()
    {
        var campos = new List<CampoLaudo>
        {
            new() { Chave = "c1", Tipo = TipoCampo.Numero, Unidade = "cm" },
            new() { Chave = "c2", Tipo = TipoCampo.Escolha, Opcoes = ["direito", "esquerdo"] },
            new() { Chave = "c3", Tipo = TipoCampo.Escolha, Opcoes = ["leve", "moderada"], Padrao = "moderada" },
        };
        var n = AcoesDaDoutora.DaFrase("Cisto de {c1} no rim {c2}, {c3}.", campos);
        Assert.Equal(3, n.Campos!.Count);
        Assert.Equal(new Dictionary<string, string?> { ["c2"] = "direito", ["c3"] = "moderada" }, n.Valores);   // c1 fica vazio ("—")
    }

    [Fact]
    public void Estrutura_no_comeco_ou_depois_de_outra_e_nao_repete()
    {
        var l = Laudo();
        AplicadorMarina.Aplicar(l, AcoesDaDoutora.IncluirEstrutura(l, "Vesícula.", depoisDe: l.Estruturas[0]));
        AplicadorMarina.Aplicar(l, AcoesDaDoutora.IncluirEstrutura(l, "Pâncreas", depoisDe: null));
        Assert.Equal(["Pâncreas", "Fígado", "Vesícula", "Baço"], l.Estruturas.Select(e => e.Nome));
        Assert.Throws<RegraNegocioException>(() => AcoesDaDoutora.IncluirEstrutura(l, "figado", null));
        Assert.Throws<RegraNegocioException>(() => AcoesDaDoutora.IncluirEstrutura(l, "  ", null));
    }

    [Fact]
    public void Conclusao_normal_e_trocada_lapis_troca_e_mais_acrescenta()
    {
        var l = Laudo();
        Assert.Equal("trocar", AcoesDaDoutora.Conclusao(l, "Esteatose hepática leve.", editar: false).Modo);
        l.Conclusao = "Esteatose hepática leve.";
        Assert.Equal("acrescentar", AcoesDaDoutora.Conclusao(l, "Cisto renal.", editar: false).Modo);
        Assert.Equal("trocar", AcoesDaDoutora.Conclusao(l, "Exame normal.", editar: true).Modo);
    }

    [Fact]
    public void Linha_ainda_nao_salva_pede_para_esperar()
    {
        var l = Laudo();
        var nova = new LinhaLaudoEdicao { Texto = "Acabei de digitar." };
        l.Estruturas[0].Linhas.Add(nova);
        var ex = Assert.Throws<RegraNegocioException>(() => AcoesDaDoutora.Tirar(l, l.Estruturas[0], nova));
        Assert.Contains("salvar", ex.Message);
        Assert.Throws<RegraNegocioException>(() => AcoesDaDoutora.Digitado("   "));
    }
}

/// <summary>Os botões no banco de teste: entra direto, fica no histórico como clique e desfazer volta.</summary>
[Collection("banco")]
public class MarinaBotoesBancoTestes
{
    private static BancoEconcenter B => BancoTeste.Banco;
    private static readonly QuemPediu Clique = QuemPediu.PcClique;

    [FatoBanco]
    public async Task Botoes_entram_direto_com_historico_e_desfazer_volta_um_por_vez()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        var l = (await LaudoRepositorio.LerAsync(B, t.Laudo))!;
        var figado = l.Estruturas[0];
        await MarinaRepositorio.AplicarDiretoAsync(B, AcoesDaDoutora.Editar(l, figado, figado.Linhas[1], new LinhaNova("Esteatose leve.")), Clique);
        l = (await LaudoRepositorio.LerAsync(B, t.Laudo))!;
        await MarinaRepositorio.AplicarDiretoAsync(B, AcoesDaDoutora.Tirar(l, l.Estruturas[1], l.Estruturas[1].Linhas[0]), Clique);

        l = (await LaudoRepositorio.LerAsync(B, t.Laudo))!;
        Assert.Equal("Esteatose leve.", l.Estruturas[0].Linhas[1].Texto);
        Assert.Single(l.Estruturas[1].Linhas, x => !x.Removida);
        Assert.Empty(await MarinaRepositorio.PendentesAsync(B, t.Laudo));                       // sem amarelo
        var h = await MarinaRepositorio.HistoricoDetalhadoAsync(B, t.Laudo);
        Assert.All(h, x => Assert.Equal("clique", x.Forma));
        Assert.Contains(h, x => x.Acao == "confirmar" && x.Antes == "Ecotextura homogênea." && x.Depois == "Esteatose leve.");

        Assert.NotNull(await MarinaRepositorio.DesfazerAsync(B, t.Laudo, Clique));             // volta o ×
        l = (await LaudoRepositorio.LerAsync(B, t.Laudo))!;
        Assert.Equal(2, l.Estruturas[1].Linhas.Count(x => !x.Removida));
        Assert.Equal("Esteatose leve.", l.Estruturas[0].Linhas[1].Texto);
        Assert.NotNull(await MarinaRepositorio.DesfazerAsync(B, t.Laudo, Clique));             // volta o ✎
        l = (await LaudoRepositorio.LerAsync(B, t.Laudo))!;
        Assert.Equal("Ecotextura homogênea.", l.Estruturas[0].Linhas[1].Texto);
        Assert.Empty(await MarinaRepositorio.PendentesAsync(B, t.Laudo));                       // botão desfeito não volta ao amarelo
    }

    [FatoBanco]
    public async Task Estrutura_nova_e_conclusao_pelos_botoes()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        var l = (await LaudoRepositorio.LerAsync(B, t.Laudo))!;
        await MarinaRepositorio.AplicarDiretoAsync(B, AcoesDaDoutora.IncluirEstrutura(l, "Vesícula biliar", depoisDe: l.Estruturas[0]), Clique);
        await MarinaRepositorio.AplicarDiretoAsync(B, AcoesDaDoutora.Conclusao(l, "Esteatose hepática leve.", editar: true), Clique);
        l = (await LaudoRepositorio.LerAsync(B, t.Laudo))!;
        Assert.Equal(["Fígado", "Vesícula biliar", "Baço"], l.Estruturas.Select(e => e.Nome));
        Assert.Equal("Esteatose hepática leve.", l.Conclusao);
        var e = l.Estruturas[1];
        await MarinaRepositorio.AplicarDiretoAsync(B, AcoesDaDoutora.IncluirNoFim(l, e, new LinhaNova("Vesícula normodistendida.")), Clique);
        l = (await LaudoRepositorio.LerAsync(B, t.Laudo))!;
        Assert.Equal(["Vesícula normodistendida."], l.Estruturas[1].Linhas.Select(x => x.Texto));
    }
}
