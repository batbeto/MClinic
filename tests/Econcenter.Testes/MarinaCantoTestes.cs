using System.Text.Json.Nodes;
using Econcenter.Core.Dominio;
using Econcenter.Dados.Marina;
using Econcenter.Dados.Repositorios;

namespace Econcenter.Testes;

/// <summary>Parte 07 — o que a tela Laudos manda para a Marina do canto: o laudo aberto (formato do kit) e a fila do dia.</summary>
public class MarinaCantoTestes
{
    private static LaudoEdicao Laudo(bool estrutura = true, string status = StatusLaudo.Rascunho) => new()
    {
        Id = 7, Exame = "Abdome total", UsaEstrutura = estrutura, Status = status, Conclusao = "Exame normal.",
        Estruturas = [new() { Id = 10, Nome = "Fígado", Linhas = [new() { Id = 100, Texto = "Fígado normal." }] }],
    };

    [Fact]
    public void Contexto_tem_a_chave_do_kit_o_laudo_e_o_rotulo()
    {
        var c = JsonNode.Parse(TelaKit.Contexto("AT-000451", "Maria das Dores Silva", Laudo(), ["Abdome total", "Tireoide"], false)!)!;
        Assert.Equal("AT-000451|Abdome total", (string)c["key"]!);
        Assert.Equal("Maria das · Abdome total", (string)c["rotulo"]!);
        Assert.Equal(2, c["exames"]!.AsArray().Count);
        Assert.Equal(TradutorKit.LaudoParaKit(Laudo()).ToJsonString(), c["L"]!.ToJsonString());
        Assert.False((bool)c["fechado"]!);
    }

    [Fact]
    public void Sem_contexto_quando_nao_ha_o_que_a_Marina_mexer()
    {
        Assert.Null(TelaKit.Contexto("AT-1", "Maria", null, [], false));
        Assert.Null(TelaKit.Contexto("AT-1", "Maria", Laudo(estrutura: false), [], false));   // texto livre
        Assert.Null(TelaKit.Contexto("AT-1", "Maria", Laudo(), [], travadoEmOutro: true));
        Assert.True((bool)JsonNode.Parse(TelaKit.Contexto("AT-1", "Maria", Laudo(status: StatusLaudo.Pronto), [], false)!)!["fechado"]!);   // confirmado: ainda imprime
    }

    [Fact]
    public void Fila_vai_com_o_codigo_os_exames_e_o_status_e_sem_os_finalizados()
    {
        ItemFilaLaudo F(string cod, string nome, string st, params string[] ex) =>
            new(1, cod, DateTime.Today, false, st, null, 1, "PAC-1", nome, null, ex, 0);
        var j = JsonNode.Parse(TelaKit.Pacientes([F("AT-1", "Maria", StatusAtendimento.Atendendo, "Abdome total"), F("AT-2", "Joana", StatusAtendimento.Finalizado, "Tireoide"),
                                                  F("AT-3", "Rita", StatusAtendimento.Aguardando, "Mamas", "Tireoide")]))!.AsArray();
        Assert.Equal(["AT-1", "AT-3"], j.Select(x => (string)x!["code"]!));
        Assert.Equal(("Rita", "aguardando", 2), ((string)j[1]!["nome"]!, (string)j[1]!["status"]!, j[1]!["exames"]!.AsArray().Count));
    }
}
