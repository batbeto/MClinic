using Econcenter.Core.Dominio;
using Econcenter.Dados;
using Econcenter.Dados.Implantacao;
using Econcenter.Dados.Repositorios;

namespace Econcenter.Testes;

public class ConfigPostgresTestes
{
    private const string HbaPadrao = """
        # TYPE  DATABASE        USER            ADDRESS                 METHOD
        local   all             all                                     scram-sha-256
        host    all             all             127.0.0.1/32            scram-sha-256
        host    all             all             ::1/128                 scram-sha-256
        """;

    [Fact]
    public void Libera_so_o_app_na_rede_local_sem_duplicar()
    {
        var uma = ConfigPostgres.LiberarRedeLocal(HbaPadrao, "econcenter");
        var linhas = uma.Split(Environment.NewLine);
        var regra = Assert.Single(linhas, l => l.Contains(ConfigPostgres.Marca));
        Assert.Matches(@"^host\s+econcenter\s+econcenter_app\s+samenet\s+scram-sha-256", regra);
        Assert.True(Array.IndexOf(linhas, regra) < Array.FindIndex(linhas, l => l.StartsWith("host    all")));   // vem antes das outras
        Assert.True(ConfigPostgres.RedeLocalLiberada(uma, "econcenter"));
        Assert.Equal(uma, ConfigPostgres.LiberarRedeLocal(uma, "econcenter"));   // rodar de novo não duplica
        Assert.False(ConfigPostgres.RedeLocalLiberada(HbaPadrao, "econcenter"));
    }

    [Fact]
    public void Escuta_na_rede()
    {
        var conf = "#listen_addresses = 'localhost'\t\t# what IP address(es) to listen on;\nport = 5432\n";
        var novo = ConfigPostgres.EscutarNaRede(conf);
        Assert.Contains("listen_addresses = '*'", novo);
        Assert.DoesNotContain("#listen_addresses", novo);
        Assert.Contains("port = 5432", novo);
        Assert.Equal(novo, ConfigPostgres.EscutarNaRede(novo));
        Assert.Contains("listen_addresses = '*'", ConfigPostgres.EscutarNaRede("port = 5432\n"));   // sem a linha: acrescenta
    }
}

[Collection("banco")]
public class EstacaoInstaladorTestes
{
    private static BancoEconcenter B => BancoTeste.Banco;

    [FatoBanco]
    public async Task Registra_o_computador_uma_vez_e_atualiza_o_local()
    {
        var nome = "TESTE-" + Random.Shared.Next(100000, 999999);
        await Assert.ThrowsAsync<RegraNegocioException>(() => EstacoesRepositorio.RegistrarAsync(B, "nome com espaço", null, null));
        var c1 = await EstacoesRepositorio.RegistrarAsync(B, nome.ToLowerInvariant(), "Recepção", "1.0.0");
        var c2 = await EstacoesRepositorio.RegistrarAsync(B, nome, "Laudo", "1.0.1");
        Assert.StartsWith("EST-", c1);
        Assert.Equal(c1, c2);   // mesmo computador: atualiza, não cria outro
        await using var con = await B.AbrirAsync();
        await using var c = new Npgsql.NpgsqlCommand("SELECT local, versao_app FROM econ.estacoes WHERE nome_pc = @n", con);
        c.Parameters.AddWithValue("n", nome);
        await using var r = await c.ExecuteReaderAsync();
        Assert.True(await r.ReadAsync());
        Assert.Equal(("Laudo", "1.0.1"), (r.GetString(0), r.GetString(1)));
    }
}
