using Econcenter.Core.Dominio;
using Econcenter.Dados;
using Econcenter.Dados.Repositorios;
using Npgsql;

namespace Econcenter.Testes;

[Collection("banco")]
public class FundoLoginTestes
{
    private static BancoEconcenter B => BancoTeste.Banco;

    [Fact]
    public void Credito_do_desenvolvedor_sem_cpf()
    {
        Assert.Equal("Desenvolvido por Adalberto Maia da Silva · CNPJ 65.479.772/0001-01 · Caicó/RN", Desenvolvedor.Credito);
        Assert.DoesNotContain("050.383", Desenvolvedor.Credito);
    }

    [FatoBanco]
    public async Task Fundo_do_login_salva_le_e_volta_ao_padrao()
    {
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3 };
        var (d, _) = await ClinicaRepositorio.ObterAsync(B);
        await Assert.ThrowsAsync<RegraNegocioException>(() => ClinicaRepositorio.SalvarFundoLoginAsync(B, d.VersaoLinha, new LogoClinica(png, "image/gif")));
        var v = await ClinicaRepositorio.SalvarFundoLoginAsync(B, d.VersaoLinha, new LogoClinica(png, "image/png"));
        Assert.Equal(png, (await ClinicaRepositorio.FundoLoginAsync(B))!.Bytes);
        await Assert.ThrowsAsync<ConflitoEdicaoException>(() => ClinicaRepositorio.SalvarFundoLoginAsync(B, d.VersaoLinha, null));   // versão velha

        // A auditoria registra que mudou, sem guardar a imagem
        await using (var con = await B.AbrirAsync())
        await using (var c = new NpgsqlCommand("SELECT depois::text FROM econ.auditoria WHERE tabela = 'clinica' ORDER BY id DESC LIMIT 1", con))
        {
            var depois = (string)(await c.ExecuteScalarAsync())!;
            Assert.Contains("(imagem)", depois);
            Assert.DoesNotContain("iVBOR", depois);
        }

        await ClinicaRepositorio.SalvarFundoLoginAsync(B, v, null);
        Assert.Null(await ClinicaRepositorio.FundoLoginAsync(B));
    }
}
