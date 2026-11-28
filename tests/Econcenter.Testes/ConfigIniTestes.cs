using Econcenter.Core;
using Econcenter.Core.Configuracao;

namespace Econcenter.Testes;

public class ConfigIniTestes
{
    private sealed class CifradorFalso : ICifradorLocal
    {
        public string Cifrar(string t) => Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(new string(t.Reverse().ToArray())));
        public string Decifrar(string c) => new(System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(c)).Reverse().ToArray());
    }

    [Fact]
    public void Le_todas_as_secoes()
    {
        var cfg = ConfigIni.Interpretar("""
            ; comentário
            [Servidor]
            Nome=SERVIDOR
            Porta=5433
            Banco=econcenter
            Usuario=econcenter_app
            Senha=texto:abc
            SSL=Exigir
            [Estacao]
            Nome=RECEPCAO-01
            [Arquivos]
            Pasta=\\SERVIDOR\Econcenter
            """);
        Assert.Equal("SERVIDOR", cfg.ServidorNome);
        Assert.Equal(5433, cfg.Porta);
        Assert.Equal("RECEPCAO-01", cfg.EstacaoNome);
        Assert.Equal(@"\\SERVIDOR\Econcenter", cfg.PastaArquivos);
        Assert.True(cfg.SenhaPrecisaCifrar);
    }

    [Fact]
    public void Cifra_na_primeira_vez_e_continua_lendo_a_mesma_senha()
    {
        var c = new CifradorFalso();
        var cfg = ConfigIni.Interpretar("[Servidor]\nSenha=texto:S3nh@\n").ComSenhaCifrada(c);
        Assert.StartsWith(ConfigIni.PrefixoCifrado, cfg.SenhaArmazenada);
        Assert.DoesNotContain("S3nh@", cfg.SenhaArmazenada);
        Assert.Equal("S3nh@", cfg.ObterSenha(c));
    }

    [Fact]
    public void Gerar_e_ler_de_novo_da_o_mesmo_resultado()
    {
        var orig = new ConfigIni { ServidorNome = "SRV", Porta = 5432, SenhaArmazenada = "dpapi:xyz", EstacaoNome = "LAUDO-01" };
        var lido = ConfigIni.Interpretar(orig.Gerar());
        Assert.Equal(orig with { }, lido with { PastaArquivos = orig.PastaArquivos });
    }

    [Fact]
    public void Arquivo_ausente_da_ERRO_CFG_01()
    {
        var ex = Assert.Throws<ConfigIniException>(() => ConfigIni.Ler(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".ini")));
        Assert.Equal(ErrosConexaoCodigos.ConfigAusente, ex.Codigo);
    }

    [Fact]
    public void Porta_invalida_da_ERRO_CFG_02()
    {
        var ex = Assert.Throws<ConfigIniException>(() => ConfigIni.Interpretar("[Servidor]\nPorta=abc\n"));
        Assert.Equal(ErrosConexaoCodigos.ConfigInvalido, ex.Codigo);
    }
}
