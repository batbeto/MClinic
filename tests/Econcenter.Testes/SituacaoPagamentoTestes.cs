using Econcenter.Core.Dominio;

namespace Econcenter.Testes;

public class SituacaoPagamentoTestes
{
    [Theory]
    [InlineData(160, 160, "Pago total", 0)]
    [InlineData(160, 150, "Pago parcial · falta R$ 10,00", 10)]
    [InlineData(160, 0, "Não pago", 160)]
    [InlineData(160, 170, "Pago a mais · R$ 10,00 acima do valor", 0)]
    public void Indica_total_parcial_ou_a_mais(decimal total, decimal pago, string rotulo, decimal falta)
    {
        var s = SituacaoPagamento.De(total, pago);
        Assert.Equal((rotulo, falta), (s.Rotulo, s.Falta));
        Assert.Equal(falta > 0 && pago > 0, s.Parcial && pago > 0);
    }

    [Fact]
    public void Dica_ao_digitar_o_valor()
    {
        Assert.Equal("Pagamento total: quita o atendimento.", SituacaoPagamento.Dica(160, 0, "160,00"));
        Assert.Equal("Pagamento parcial: depois deste ainda falta R$ 10,00.", SituacaoPagamento.Dica(160, 0, "150"));
        Assert.Equal("Pagamento total: quita o atendimento.", SituacaoPagamento.Dica(160, 150, "10"));
        Assert.Equal("Falta receber R$ 10,00.", SituacaoPagamento.Dica(160, 150, ""));
    }
}
