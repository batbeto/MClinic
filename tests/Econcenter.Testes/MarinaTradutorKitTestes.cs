using System.Text.Json.Nodes;
using Econcenter.Core.Dominio;
using Econcenter.Dados.Marina;
using Econcenter.Dados.Repositorios;

namespace Econcenter.Testes;

/// <summary>
/// Tradução sugestão do kit (nome/texto, como o protótipo) ↔ PropostaMarina (ids estáveis). Sem banco.
/// </summary>
public class MarinaTradutorKitTestes
{
    private static readonly QuemPediu Voz = new("pc", "voz");

    private static LaudoEdicao Laudo()
    {
        LinhaLaudoEdicao L(long id, string t) => new() { Id = id, Texto = t };
        return new LaudoEdicao
        {
            Id = 7, Conclusao = "Exame ultrassonográfico dentro dos limites da normalidade.",
            Estruturas =
            [
                new() { Id = 10, Nome = "Fígado", Linhas = [L(100, "Fígado de forma normal."), L(101, "Ecotextura homogênea."), L(102, "Sem lesões focais.")] },
                new() { Id = 20, Nome = "Baço", Linhas = [L(200, "Baço normal."), L(201, "Ecotextura preservada.")] },
                new() { Id = 30, Nome = "Rins", Removida = true },
            ],
        };
    }

    private static JsonObject K(string json) => (JsonObject)JsonNode.Parse(json)!;

    [Fact]
    public void Trocar_acha_a_linha_pelo_texto_e_a_estrutura_sem_acento()
    {
        var p = TradutorKit.DeKit(K("""{"tipo":"trocar","est":"figado","alvo":"Ecotextura homogênea.","nova":{"t":"Esteatose {c1}.","c":[],"v":{"c1":"leve"}},"falou":"fígado com esteatose leve"}"""), Laudo(), Voz);
        Assert.Equal((10L, 101L), (p.EstruturaId!.Value, p.LinhaId!.Value));
        Assert.Equal("Fígado", p.Estrutura);
        Assert.Equal("Esteatose {c1}.", p.Nova!.Texto);
        Assert.Equal("leve", p.Nova.Valores!["c1"]);
        Assert.Equal(("pc", "voz", 7L), (p.Origem, p.Forma, p.LaudoId));
        Assert.Equal("fígado com esteatose leve", p.Falado);
    }

    [Fact]
    public void Incluir_depois_antes_ou_no_comeco()
    {
        var l = Laudo();
        var depois = TradutorKit.DeKit(K("""{"tipo":"incluir","est":"Baço","aposT":"Baço normal.","nova":{"t":"Cisto.","c":[],"v":{}}}"""), l, Voz);
        Assert.Equal((200L, "apos"), (depois.RefLinhaId!.Value, depois.Destino));
        var antes = TradutorKit.DeKit(K("""{"tipo":"incluir","est":"Baço","antesT":"Ecotextura preservada.","nova":{"t":"Cisto.","c":[],"v":{}}}"""), l, Voz);
        Assert.Equal((201L, "antes"), (antes.RefLinhaId!.Value, antes.Destino));
        var inicio = TradutorKit.DeKit(K("""{"tipo":"incluir","est":"Baço","inicio":true,"nova":{"t":"Cisto.","c":[],"v":{}}}"""), l, Voz);
        Assert.Equal("inicio", inicio.Destino);

        // aplicado no laudo: o "antes" entra antes da referência e o "início" no começo
        AplicadorMarina.Aplicar(l, antes);
        AplicadorMarina.Aplicar(l, inicio);
        Assert.Equal(["Cisto.", "Baço normal.", "Cisto.", "Ecotextura preservada."], l.Estruturas[1].Linhas.Select(x => x.Texto));
    }

    [Fact]
    public void Mover_e_trocar_de_lugar_viram_ids_relativos()
    {
        var l = Laudo();
        var m = TradutorKit.DeKit(K("""{"tipo":"mover","est":"Fígado","alvo":"Fígado de forma normal.","modo":"apos","ref":"Sem lesões focais."}"""), l, Voz);
        Assert.Equal((100L, "apos", 102L), (m.LinhaId!.Value, m.Destino, m.RefLinhaId!.Value));
        var t = TradutorKit.DeKit(K("""{"tipo":"trocar_pos","est":"Fígado","alvo":"Ecotextura homogênea.","com":"Sem lesões focais."}"""), l, Voz);
        Assert.Equal((101L, 102L), (t.LinhaId!.Value, t.RefLinhaId!.Value));
        var me = TradutorKit.DeKit(K("""{"tipo":"mover_estrutura","est":"Baço","modo":"inicio"}"""), l, Voz);
        Assert.Equal((20L, "inicio"), (me.EstruturaId!.Value, me.Destino));
        var te = TradutorKit.DeKit(K("""{"tipo":"trocar_estruturas","est":"Baço","com":"Fígado"}"""), l, Voz);
        Assert.Equal((20L, 10L), (te.EstruturaId!.Value, te.RefEstruturaId!.Value));
        var o = TradutorKit.DeKit(K("""{"tipo":"ordenar_estruturas","est":"Fígado","ordem":["Baço","Fígado","Rins"]}"""), l, Voz);
        Assert.Equal([20L, 10L], o.Ordem!);     // a removida não entra
    }

    [Fact]
    public void Conclusao_normal_e_trocada_e_a_outra_acrescentada()
    {
        var l = Laudo();
        Assert.Equal("trocar", TradutorKit.DeKit(K("""{"tipo":"conclusao","nova":{"t":"Esteatose.","c":[],"v":{}}}"""), l, Voz).Modo);
        l.Conclusao = "Esteatose hepática leve.";
        Assert.Equal("acrescentar", TradutorKit.DeKit(K("""{"tipo":"conclusao","nova":{"t":"Cisto renal.","c":[],"v":{}}}"""), l, Voz).Modo);
        Assert.Equal("trocar", TradutorKit.DeKit(K("""{"tipo":"conclusao","modo":"trocar","nova":{"t":"Cisto renal.","c":[],"v":{}}}"""), l, Voz).Modo);
    }

    [Fact]
    public void Linha_que_nao_existe_mais_avisa_em_portugues()
    {
        var ex = Assert.Throws<RegraNegocioException>(() =>
            TradutorKit.DeKit(K("""{"tipo":"tirar","est":"Fígado","alvo":"Linha que já saiu."}"""), Laudo(), Voz));
        Assert.Contains("O laudo mudou", ex.Message);
        Assert.Throws<RegraNegocioException>(() => TradutorKit.DeKit(K("""{"tipo":"tirar_estrutura","est":"Rins"}"""), Laudo(), Voz));
    }

    [Fact]
    public void Volta_para_o_formato_do_kit_igual_ao_que_foi()
    {
        var l = Laudo();
        foreach (var json in new[]
        {
            """{"tipo":"trocar","est":"Fígado","alvo":"Ecotextura homogênea.","nova":{"t":"Esteatose.","c":[],"v":{}}}""",
            """{"tipo":"incluir","est":"Baço","aposT":"Baço normal.","nova":{"t":"Cisto.","c":[],"v":{}}}""",
            """{"tipo":"mover","est":"Fígado","alvo":"Fígado de forma normal.","modo":"apos","ref":"Sem lesões focais."}""",
            """{"tipo":"trocar_estruturas","est":"Baço","com":"Fígado"}""",
            """{"tipo":"incluir_estrutura","est":"Vesícula","pos":"Fígado"}""",
        })
        {
            var ida = K(json);
            var volta = TradutorKit.ParaKit(TradutorKit.DeKit(ida, l, Voz), l);
            foreach (var (campo, valor) in ida)
                Assert.Equal(valor!.ToJsonString(), volta[campo]?.ToJsonString());
        }
    }

    [Fact]
    public void Laudo_vai_para_o_kit_sem_as_tiradas_e_na_ordem_da_tela()
    {
        var l = Laudo();
        l.Estruturas[0].Linhas[2].Removida = true;
        var k = TradutorKit.LaudoParaKit(l);
        var ests = k["ests"]!.AsArray();
        Assert.Equal(["Fígado", "Baço"], ests.Select(e => e!["nome"]!.GetValue<string>()));
        Assert.Equal(["Fígado de forma normal.", "Ecotextura homogênea."], ests[0]!["linhas"]!.AsArray().Select(x => x!["t"]!.GetValue<string>()));
        Assert.Equal(l.Conclusao, k["conclusao"]!.GetValue<string>());
        // o kit numera as linhas da mesma forma que o C# (PosicoesLaudo)
        Assert.Equal(PosicoesLaudo.Linhas(l).Count, ests.Sum(e => e!["linhas"]!.AsArray().Count));
    }

    [Fact]
    public void Quem_aceita_so_os_valores_do_banco()
    {
        Assert.Equal(new QuemPediu("celular", "voz"), PonteMarina.Quem(JsonNode.Parse("""{"onde":"celular","origem":"voz"}""")));
        Assert.Equal(new QuemPediu("pc", "texto"), PonteMarina.Quem(JsonNode.Parse("""{"onde":"lua","origem":"telepatia"}""")));
        Assert.Equal(new QuemPediu("pc", "texto"), PonteMarina.Quem(null));
        Assert.Equal(new QuemPediu("pc", "clique"), PonteMarina.Quem(JsonNode.Parse("""{"onde":"pc","origem":"manual"}""")));   // botão no kit
    }
}
