using Econcenter.Dados;

namespace Econcenter.Testes;

public class DadosTestes
{
    [Fact]
    public void Migracoes_estao_embutidas_e_em_ordem()
    {
        var m = Migrador.Disponiveis();
        Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22 }, m.Select(x => x.Versao).ToArray());
        Assert.Equal(BancoEconcenter.VersaoEsperada, m[^1].Versao);
    }

    [Fact]
    public void Notificacao_do_banco_e_interpretada()
    {
        var x = EscutaMudancas.Interpretar("""{"tabela":"atendimentos","id":"7","acao":"INSERT","estacao":"RECEPCAO-01"}""");
        Assert.Equal(new EscutaMudancas.Mudanca("atendimentos", 7, "INSERT", "RECEPCAO-01"), x);
    }
}
