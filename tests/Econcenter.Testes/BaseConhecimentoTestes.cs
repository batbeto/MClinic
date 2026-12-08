using System.Text.Json.Nodes;
using Econcenter.Dados;
using Econcenter.Dados.Conhecimento;
using Econcenter.Dados.Repositorios;

namespace Econcenter.Testes;

/// <summary>Base de conhecimento (implantação) e os dados da Marina — sem banco.</summary>
public class BaseConhecimentoTestes
{
    [Fact]
    public void Pacote_embutido_tem_o_conhecimento_da_Dra_e_nada_de_paciente_ou_financeiro()
    {
        var json = BaseConhecimento.Embutido();
        Assert.NotNull(json);
        var p = JsonNode.Parse(json)!.AsObject();
        Assert.Equal(BaseConhecimento.Formato, (string?)p["formato"]);
        Assert.True(p["exames"]!.AsArray().Count >= 20);
        Assert.True(p["estruturas"]!.AsArray().Sum(e => e!["frases"]!.AsArray().Count) >= 500);   // palavras-chave
        Assert.True(p["conclusoes_gerais"]!.AsArray().Count >= 200);
        // só conhecimento: nenhum campo de preço, paciente, usuário, laudo ou convênio
        foreach (var proibido in new[] { "preco_particular", "custo_estimado", "\"pacientes\"", "\"usuarios\"", "\"laudos\"", "\"convenios\"", "senha" })
            Assert.DoesNotContain(proibido, json, StringComparison.OrdinalIgnoreCase);
        Assert.All(p["exames"]!.AsArray(), x => Assert.Null(x!["preco"]));
    }

    [Fact]
    public void Dados_da_Marina_no_formato_do_prototipo()
    {
        var pacote = """
            {"formato":"econcenter-base-conhecimento","versao":1,
             "estruturas":[{"nome":"Fígado","frases":[{"rotulo":"Esteatose","texto":"Esteatose {c1}.","campos":[{"chave":"c1","tipo":"escolha","opcoes":["leve","moderada"]}],"conclusao":"Esteatose hepática."}]}],
             "exames":[{"nome":"Abdome total","conclusao_normal":"Normal.","modelos":[{"nome":"Padrão","padrao":true,"titulo":"ULTRASSONOGRAFIA","estruturas":[
                {"nome":"Fígado","linhas":[{"texto":"Fígado normal.","campos":[],"impressa":true},{"texto":"Opcional.","campos":[],"impressa":false}]}]}],
                "conclusoes":[{"texto":"Cálculo de {c1} cm.","campos":[{"chave":"c1","tipo":"numero"}]}]}],
             "conclusoes_gerais":[{"texto":"Exame normal.","campos":[]}]}
            """;
        var k = JsonNode.Parse(ConhecimentoKit.ParaKit(pacote))!.AsObject();
        var m = k["MOD"]!["Abdome total"]![0]!;
        Assert.Equal(("Padrão", true, "Normal."), ((string)m["modelo"]!, (bool)m["padrao"]!, (string)m["conclusao"]!));
        var l0 = m["estruturas"]![0]!["linhas"]![0]!.AsArray();                                    // [texto, campos, não imprime]
        Assert.Equal(("Fígado normal.", 0, false), ((string)l0[0]!, l0[1]!.AsArray().Count, (bool)l0[2]!));
        Assert.True((bool)m["estruturas"]![0]!["linhas"]![1]![2]!);
        Assert.Equal("Esteatose", (string)k["LIB"]!["Fígado"]![0]![0]!);
        Assert.Equal("Esteatose hepática.", (string)k["LIB"]!["Fígado"]![0]![3]!);
        Assert.Equal("Abdome total", (string)k["CONC"]![0]![2]!);
        Assert.Equal(2, k["CONC"]!.AsArray().Count);
    }
}

/// <summary>Base de conhecimento no banco de teste: só acrescenta o que falta, nunca duplica, nunca mexe no que existe.</summary>
[Collection("banco")]
public class BaseConhecimentoBancoTestes
{
    private static BancoEconcenter B => BancoTeste.Banco;

    private static string Pacote(string sufixo) => $$$"""
        {"formato":"econcenter-base-conhecimento","versao":1,
         "estruturas":[{"nome":"Estrutura teste {{{sufixo}}}","frases":[{"rotulo":"chave","texto":"Frase teste {{{sufixo}}} de {c1} cm.","campos":[{"chave":"c1","tipo":"numero","unidade":"cm"}]}]}],
         "vinculos":[],
         "exames":[{"nome":"Exame teste {{{sufixo}}}","tuss":null,"duracao_min":30,"conclusao_normal":"Normal.","modelos":[
            {"nome":"Padrão","padrao":true,"titulo":"US TESTE","estruturas":[{"nome":"Estrutura teste {{{sufixo}}}","estrutura":"Estrutura teste {{{sufixo}}}","linhas":[
              {"texto":"Frase teste {{{sufixo}}} de {c1} cm.","campos":[{"chave":"c1","tipo":"numero","unidade":"cm"}],"impressa":true,
               "frase":{"estrutura":"Estrutura teste {{{sufixo}}}","texto":"Frase teste {{{sufixo}}} de {c1} cm."}}]}]}],
            "conclusoes":[{"texto":"Conclusão teste {{{sufixo}}}.","campos":[]}]}],
         "conclusoes_gerais":[]}
        """;

    [FatoBanco]
    public async Task Importar_acrescenta_uma_vez_e_de_novo_nao_duplica()
    {
        var s = Guid.NewGuid().ToString("N")[..8];
        var r1 = await BaseConhecimento.ImportarAsync(B, Pacote(s));
        Assert.Equal((1, 1, 1, 1, 1), (r1.Exames, r1.Estruturas, r1.Frases, r1.Modelos, r1.Conclusoes));
        var r2 = await BaseConhecimento.ImportarAsync(B, Pacote(s));
        Assert.Equal(0, r2.Novos);
        Assert.Equal(1, r2.ModelosQueJaExistiam);
        Assert.Contains("nada novo", r2.Texto);

        // a frase do modelo aponta para a palavra-chave da estrutura (mesmo id) e o exame não tem preço
        var exp = JsonNode.Parse(await BaseConhecimento.ExportarAsync(B, "teste"))!;
        var ex = exp["exames"]!.AsArray().Single(x => (string)x!["nome"]! == $"Exame teste {s}")!;
        var linha = ex["modelos"]![0]!["estruturas"]![0]!["linhas"]![0]!;
        Assert.Equal($"Estrutura teste {s}", (string)linha["frase"]!["estrutura"]!);
        Assert.Null(ex["preco"]);
    }

    [FatoBanco]
    public async Task Exportar_do_banco_e_importar_de_novo_nao_muda_nada()
    {
        var pacote = await BaseConhecimento.ExportarAsync(B, "teste");
        var r = await BaseConhecimento.ImportarAsync(B, pacote);
        Assert.Equal(0, r.Novos);
    }

    [FatoBanco]
    public async Task Pacote_de_outro_sistema_e_recusado()
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => BaseConhecimento.ImportarAsync(B, """{"formato":"outra-coisa"}"""));
        await Assert.ThrowsAsync<InvalidDataException>(() => BaseConhecimento.ImportarAsync(B, """{"formato":"econcenter-base-conhecimento","versao":99}"""));
    }
}
