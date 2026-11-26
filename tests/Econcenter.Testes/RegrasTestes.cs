using Econcenter.Core.Dominio;
using Econcenter.Core.Seguranca;

namespace Econcenter.Testes;

public class CodigosTestes
{
    [Theory]
    [InlineData("PAC", 0, "PAC-000000")]
    [InlineData("EX", 16, "EX-000016")]
    [InlineData("AT", 451, "AT-000451")]
    public void Formata_com_seis_digitos_a_partir_de_zero(string p, long id, string esperado) =>
        Assert.Equal(esperado, Codigos.Formatar(p, id));

    [Fact]
    public void Exame_do_atendimento() => Assert.Equal("AT-000451-2", Codigos.AtendimentoExame(451, 2));

    [Theory]
    [InlineData("pac-12", "PAC", 12)]
    [InlineData("PAC-000012", "PAC", 12)]
    [InlineData(" ld000003 ", "LD", 3)]
    public void Le_codigo_digitado_na_busca(string texto, string prefixo, long id)
    {
        Assert.True(Codigos.TentarLer(texto, out var p, out var i));
        Assert.Equal(prefixo, p);
        Assert.Equal(id, i);
    }
}

public class HashSenhaTestes
{
    [Fact]
    public void Confere_a_senha_certa_e_recusa_a_errada()
    {
        var h = HashSenha.Gerar("1234");
        Assert.True(HashSenha.Conferir("1234", h));
        Assert.False(HashSenha.Conferir("12345", h));
        Assert.DoesNotContain("1234$", h);
    }

    [Fact]
    public void Mesma_senha_gera_hashes_diferentes() => Assert.NotEqual(HashSenha.Gerar("a"), HashSenha.Gerar("a"));

    [Fact]
    public void Hash_invalido_nao_quebra() => Assert.False(HashSenha.Conferir("x", "lixo"));
}

