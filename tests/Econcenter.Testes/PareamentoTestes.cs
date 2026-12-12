using Econcenter.Core.Celular;

namespace Econcenter.Testes;

/// <summary>O QR code que autoriza o celular: o PC põe a impressão do certificado da clínica; o app Android lê e confere.</summary>
public class PareamentoTestes
{
    private const string Token = "AbCdEfGhIjKlMnOpQrStUvWxYz0123456789_-AbCd", Chave = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8";
    private static readonly string Ca = new('a', 64);

    [Fact]
    public void PC_poe_a_impressao_antes_do_hash_e_o_app_le_tudo()
    {
        var qr = Pareamento.ComImpressao($"https://192.168.0.10:8443/c#{Token}.{Chave}", Ca.ToUpperInvariant());
        Assert.Equal($"https://192.168.0.10:8443/c?ca={Ca}#{Token}.{Chave}", qr);
        var l = Pareamento.Ler(qr)!;
        Assert.Equal("https://192.168.0.10:8443", l.Base);
        Assert.Equal((Token, Chave, Ca), (l.Token, l.Chave, l.ImpressaoCa));
        Assert.Equal("http://192.168.0.10:8480/econcenter-clinica.crt", l.EnderecoDoCertificado());
        Assert.Equal($"https://192.168.0.11:8443/c#{Token}.{Chave}", l.EnderecoDaPagina("https://192.168.0.11:8443/"));
    }

    [Fact]
    public void QR_da_nuvem_sem_impressao_tambem_serve()
    {
        var l = Pareamento.Ler($"https://econcenter.exemplo.com.br/c#{Token}.{Chave}")!;
        Assert.Null(l.ImpressaoCa);
        Assert.Null(l.EnderecoDoCertificado());
    }

    [Theory]
    [InlineData("")]
    [InlineData("texto qualquer")]
    [InlineData("http://192.168.0.10:8443/c#" + Token + "." + Chave)]          // sem HTTPS
    [InlineData("https://192.168.0.10:8443/outra#" + Token + "." + Chave)]     // não é a página do celular
    [InlineData("https://192.168.0.10:8443/c#curto.xyz")]                     // sem token/chave
    [InlineData("https://192.168.0.10:8443/c?ca=123#" + Token + "." + Chave)] // impressão errada
    public void QR_estranho_e_recusado(string texto) => Assert.Null(Pareamento.Ler(texto));

    [Fact]
    public void Impressao_e_o_sha256_do_certificado() =>
        Assert.Equal("e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", Pareamento.Impressao([]));
}
