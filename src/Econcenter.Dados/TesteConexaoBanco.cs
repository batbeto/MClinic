using Econcenter.Core;
using Econcenter.Core.Conexao;
using Econcenter.Core.Configuracao;
using Npgsql;

namespace Econcenter.Dados;

/// <summary>
/// Os 5 passos do teste de conexão mostrados em "▸ Mais informações" no login
/// e em Configurações → Conexão com o banco (administrador).
/// Para no primeiro passo que falhar.
/// </summary>
public static class TesteConexaoBanco
{
    public static async Task<ResultadoTeste> ExecutarAsync(
        string caminhoConfig, ICifradorLocal cifrador, CancellationToken ct = default)
    {
        var etapas = new List<ResultadoEtapa>();

        var e1 = TesteRede.LerConfig(caminhoConfig, out var cfg);
        etapas.Add(e1);
        if (!e1.Ok || cfg is null) return new(etapas);

        var (e2, ips) = await TesteRede.EncontrarServidorAsync(cfg, ct);
        etapas.Add(e2);
        if (!e2.Ok) return new(etapas);

        var e3 = await TesteRede.AbrirPortaAsync(cfg, ips, ct: ct);
        etapas.Add(e3);
        if (!e3.Ok) return new(etapas);

        etapas.AddRange(await AutenticarEVerificarAsync(cfg, cifrador, ct));
        return new(etapas);
    }

    public static async Task<IReadOnlyList<ResultadoEtapa>> AutenticarEVerificarAsync(
        ConfigIni cfg, ICifradorLocal cifrador, CancellationToken ct = default)
    {
        const string t4 = "Entrar no banco de dados";
        const string t5 = "Conferir a versão do banco";
        try
        {
            await using var con = new NpgsqlConnection(BancoEconcenter.MontarStringConexao(cfg, cifrador));
            await con.OpenAsync(ct);
            var r4 = new ResultadoEtapa(EtapaTeste.Autenticar, t4, true);

            await using var cmd = new NpgsqlCommand(
                "SELECT CASE WHEN to_regclass('econ.versao_banco') IS NULL THEN 0 " +
                "ELSE (SELECT coalesce(max(versao), 0) FROM econ.versao_banco) END", con);
            var versao = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
            var r5 = versao >= BancoEconcenter.VersaoEsperada
                ? new ResultadoEtapa(EtapaTeste.VerificarVersao, t5, true)
                : new ResultadoEtapa(EtapaTeste.VerificarVersao, t5, false, ErrosConexaoCodigos.VersaoBanco,
                    $"banco na versão {versao}, o aplicativo precisa da versão {BancoEconcenter.VersaoEsperada}");
            return [r4, r5];
        }
        catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.InvalidPassword
                                                      or PostgresErrorCodes.InvalidAuthorizationSpecification)
        {
            return [new(EtapaTeste.Autenticar, t4, false, ErrosConexaoCodigos.Autenticacao,
                        $"falha de autenticação do usuário {cfg.Usuario}")];
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.InvalidCatalogName)
        {
            return [new(EtapaTeste.Autenticar, t4, false, ErrosConexaoCodigos.BancoAusente,
                        $"banco \"{cfg.Banco}\" não encontrado")];
        }
        catch (Exception ex) when (ex is NpgsqlException or TimeoutException)
        {
            return [new(EtapaTeste.Autenticar, t4, false, ErrosConexaoCodigos.Desconhecido, ex.Message)];
        }
    }
}
