using System.Text.Json.Nodes;
using Econcenter.Dados;
using Econcenter.Dados.Marina;
using Econcenter.Dados.Repositorios;

namespace Econcenter.Testes;

/// <summary>
/// A ponte JS ↔ C# no banco de teste: o que o kit da Marina manda (sugestões pelo nome e pelo texto) vira marina_propostas,
/// confirmar grava marina_historico e muda o laudo, e conflito/desfazer devolvem o estado do banco para o JS.
/// </summary>
[Collection("banco")]
public class MarinaPonteTestes
{
    private static BancoEconcenter B => BancoTeste.Banco;
    private static PonteMarina Ponte => new(B);
    private const string Voz = """{"onde":"pc","origem":"voz"}""";

    private static async Task<JsonObject> Executar(long laudo, string ids, params string[] ops) =>
        (JsonObject)JsonNode.Parse(await Ponte.ExecutarAsync(laudo, $$$"""{"ids":{{{ids}}},"ops":[{{{string.Join(",", ops)}}}]}"""))!;

    private static string Ids(JsonObject r) => r["ids"]!.ToJsonString();
    private static string[] Textos(LaudoEdicao l, string est) => [.. l.Estruturas.Single(e => e.Nome == est).Linhas.Where(x => !x.Removida).Select(x => x.Texto)];

    [FatoBanco]
    public async Task Sugestao_do_kit_vai_para_marina_propostas_e_confirmar_grava_o_historico()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        var r = await Executar(t.Laudo, "{}", $$$"""
            {"op":"propor","js":"p1","quem":{{{Voz}}},
             "prop":{"id":"p1","tipo":"trocar","est":"Fígado","alvo":"Ecotextura homogênea.","nova":{"t":"Esteatose leve.","c":[],"v":{}},"falou":"fígado com esteatose leve"}}
            """);
        Assert.Null(r["erro"]);
        var pend = Assert.Single(await MarinaRepositorio.PendentesAsync(B, t.Laudo));
        Assert.Equal((t.LinhasFigado[1], "voz"), (pend.LinhaId!.Value, pend.Forma));
        Assert.Equal(pend.Id, r["ids"]!["p1"]![0]!.GetValue<long>());

        r = await Executar(t.Laudo, Ids(r), $$$"""{"op":"decidir","acao":"confirmar","js":["p1"],"quem":{{{Voz}}}}""");
        Assert.Null(r["erro"]);
        Assert.Null(r["estado"]);                                   // deu certo: o JS já sabe como ficou
        Assert.Equal(["propor", "confirmar"], (await MarinaRepositorio.HistoricoAsync(B, t.Laudo)).Select(h => h.Acao));
        Assert.Equal("Esteatose leve.", Textos((await LaudoRepositorio.LerAsync(B, t.Laudo))!, "Fígado")[1]);
    }

    [FatoBanco]
    public async Task Botao_entra_direto_e_desfazer_devolve_o_estado()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        var r = await Executar(t.Laudo, "{}", """
            {"op":"aplicar","js":"b1","quem":{"onde":"pc","origem":"clique"},
             "prop":{"id":"b1","tipo":"mover","est":"Baço","alvo":"Baço de tamanho normal.","modo":"fim","falou":"(botão)"}}
            """);
        Assert.Null(r["erro"]);
        Assert.Equal(["Ecotextura preservada.", "Baço de tamanho normal."], Textos((await LaudoRepositorio.LerAsync(B, t.Laudo))!, "Baço"));
        Assert.Empty(await MarinaRepositorio.PendentesAsync(B, t.Laudo));

        r = await Executar(t.Laudo, Ids(r), """{"op":"desfazer"}""");
        Assert.Equal("Voltei o laudo a como estava.", r["disse"]![0]!.GetValue<string>());
        Assert.NotNull(r["estado"]);
        Assert.Equal(["Baço de tamanho normal.", "Ecotextura preservada."], Textos((await LaudoRepositorio.LerAsync(B, t.Laudo))!, "Baço"));
    }

    [FatoBanco]
    public async Task Decidir_com_versao_velha_e_conflito_e_nada_muda()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        var r = await Executar(t.Laudo, "{}", $$$"""
            {"op":"propor","js":"p1","quem":{{{Voz}}},"prop":{"tipo":"tirar","est":"Baço","alvo":"Ecotextura preservada."}}
            """);
        var id = r["ids"]!["p1"]![0]!.GetValue<long>();
        // em outro aparelho: a sugestão foi editada (versão mudou)
        await MarinaRepositorio.EditarAsync(B, id, 1, new LinhaNova("Outro texto."), new QuemPediu("celular", "voz"));

        r = await Executar(t.Laudo, $$$"""{"p1":[{{{id}}},1]}""", """{"op":"decidir","acao":"confirmar","js":["p1"]}""", """{"op":"revisar","est":"Baço","on":true}""");
        Assert.True(r["erro"]!["conflito"]!.GetValue<bool>());
        Assert.Equal(0, r["erro"]!["op"]!.GetValue<int>());
        Assert.Equal(2, Textos((await LaudoRepositorio.LerAsync(B, t.Laudo))!, "Baço").Length);
        Assert.Empty(await MarinaRepositorio.RevisadasAsync(B, t.Laudo));       // o passo seguinte não rodou
        var estado = r["estado"]!.AsObject();
        Assert.Equal(id, estado["propostas"]![0]!["_bd"]!.GetValue<long>());
        Assert.Equal(2, estado["propostas"]![0]!["_bv"]!.GetValue<int>());
    }

    [FatoBanco]
    public async Task Retirar_revisar_e_carregar_no_formato_do_kit()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        var r = await Executar(t.Laudo, "{}",
            """{"op":"propor","js":"p1","quem":""" + Voz + ""","prop":{"tipo":"incluir","est":"Fígado","aposT":"Ecotextura homogênea.","nova":{"t":"Cisto simples.","c":[],"v":{}}}}""",
            $$$"""{"op":"propor","js":"p2","quem":{{{Voz}}},"prop":{"tipo":"tirar","est":"Baço","alvo":"Baço de tamanho normal."}}""",
            """{"op":"revisar","est":"figado","on":true}""");
        Assert.Null(r["erro"]);
        r = await Executar(t.Laudo, Ids(r), """{"op":"retirar","js":"p2"}""");
        Assert.Null(r["erro"]);

        var estado = JsonNode.Parse(await Ponte.CarregarAsync(t.Laudo))!.AsObject();
        var p = Assert.Single(estado["propostas"]!.AsArray())!.AsObject();
        Assert.Equal(("incluir", "Fígado", "Ecotextura homogênea.", "Cisto simples."),
            (p["tipo"]!.GetValue<string>(), p["est"]!.GetValue<string>(), p["aposT"]!.GetValue<string>(), p["nova"]!["t"]!.GetValue<string>()));
        Assert.True(estado["revisadas"]!.AsObject().ContainsKey("Fígado"));
        Assert.Equal(["propor", "propor", "revisar", "desfazer"], estado["historico"]!.AsArray().Select(h => h!["acao"]!.GetValue<string>()));
        var retirada = (await MarinaRepositorio.HistoricoAsync(B, t.Laudo))[1].PropostaId!.Value;   // a p2
        Assert.Equal(SituacaoProposta.Desfeita, (await MarinaRepositorio.LerAsync(B, retirada))!.Situacao);
    }

    [FatoBanco]
    public async Task Pedido_de_sugestao_que_o_banco_nao_conhece_e_conflito()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        var r = await Executar(t.Laudo, "{}", """{"op":"decidir","acao":"rejeitar","js":["nao-existe"]}""");
        Assert.True(r["erro"]!["conflito"]!.GetValue<bool>());
        Assert.NotNull(r["estado"]);
    }
}
