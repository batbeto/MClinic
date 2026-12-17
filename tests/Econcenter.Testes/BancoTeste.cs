using System.Security.Cryptography;
using System.Text;
using Econcenter.Core.Configuracao;
using Econcenter.Dados;
using Npgsql;

namespace Econcenter.Testes;

/// <summary>
/// Testes de integração contra um PostgreSQL de verdade, no banco "econcenter_teste"
/// (criado com o Implantador: --banco econcenter_teste). Conecta como econcenter_app,
/// com o config.ini deste computador. Sem banco disponível, os testes são pulados.
///
///   ECON_TESTE_CONFIG = caminho do config.ini (padrão C:\ProgramData\Econcenter\config.ini)
///   ECON_TESTE_BANCO  = nome do banco de teste (padrão econcenter_teste)
///   ECON_TESTE_LOGIN / ECON_TESTE_SENHA = usuário que os testes usam para ENTRAR de verdade (V017; padrão "testes",
///                       criado só no banco de testes por tools/implantar-dev.ps1)
/// </summary>
public static class BancoTeste
{
    private static readonly Lazy<(BancoEconcenter? Banco, string Motivo)> Instancia = new(Criar);

    public static BancoEconcenter Banco => Instancia.Value.Banco ?? throw new InvalidOperationException(Instancia.Value.Motivo);
    public static string? MotivoIndisponivel => Instancia.Value.Banco is null ? Instancia.Value.Motivo : null;

    /// <summary>String de conexão do banco de teste (para simular outro computador).</summary>
    public static string StringConexao { get; private set; } = "";

    /// <summary>Id do usuário com que os testes entraram (V017: a identidade vem da sessão do banco).</summary>
    public static long UsuarioId { get; private set; }

    public static string Login => Environment.GetEnvironmentVariable("ECON_TESTE_LOGIN") ?? "testes";
    private static string Senha => Environment.GetEnvironmentVariable("ECON_TESTE_SENHA") ?? "testes-econcenter-local";

    /// <summary>Entra no banco como no app (econ.login_parametros + econ.entrar) e liga as conexões de <paramref name="banco"/> à sessão.</summary>
    public static async Task<long> EntrarAsync(BancoEconcenter banco, string login, string senha) =>
        (await EntrarComCodigoAsync(banco, login, senha)).Id;

    /// <summary>Como <see cref="EntrarAsync"/>, devolvendo também o código da sessão (só os testes de ataque usam).</summary>
    public static async Task<(long Id, string Codigo)> EntrarComCodigoAsync(BancoEconcenter banco, string login, string senha)
    {
        await using var con = await banco.AbrirAsync();
        int voltas; string salt;
        await using (var q = new NpgsqlCommand("SELECT iteracoes, salt FROM econ.login_parametros(@l)", con))
        {
            q.Parameters.AddWithValue("l", login);
            await using var r = await q.ExecuteReaderAsync();
            await r.ReadAsync();
            (voltas, salt) = (r.GetInt32(0), r.GetString(1));
        }
        await using var e = new NpgsqlCommand("SELECT resultado, usuario_id, token FROM econ.entrar(@l, @c, @e)", con);
        e.Parameters.AddWithValue("l", login);
        e.Parameters.AddWithValue("c", Core.Seguranca.HashSenha.DerivarChave(senha, voltas, salt));
        e.Parameters.AddWithValue("e", banco.Estacao);
        await using var rr = await e.ExecuteReaderAsync();
        await rr.ReadAsync();
        if (rr.GetString(0) != "ok") throw new InvalidOperationException($"O usuário {login} não entrou ({rr.GetString(0)}).");
        var id = rr.GetInt64(1);
        var codigo = rr.GetString(2);
        banco.DefinirSessao(codigo);
        banco.DefinirUsuario(id);
        return (id, codigo);
    }

    /// <summary>Outro computador no mesmo banco, já com o usuário dos testes dentro.</summary>
    public static BancoEconcenter OutroComputador(string estacao)
    {
        var b = new BancoEconcenter(StringConexao, estacao);
        EntrarAsync(b, Login, Senha).GetAwaiter().GetResult();
        return b;
    }

    private static (BancoEconcenter?, string) Criar()
    {
        var caminho = Environment.GetEnvironmentVariable("ECON_TESTE_CONFIG") ?? ConfigIni.CaminhoPadrao;
        var nomeBanco = Environment.GetEnvironmentVariable("ECON_TESTE_BANCO") ?? "econcenter_teste";
        // Fora do Windows (ex.: integração contínua): string de conexão direta, sempre como econcenter_app.
        if (Environment.GetEnvironmentVariable("ECON_TESTE_CS") is { Length: > 0 } direta)
            return Abrir(direta, nomeBanco);
        if (!OperatingSystem.IsWindows()) return (null, "Testes de banco só rodam no Windows (senha cifrada com DPAPI).");
        if (!File.Exists(caminho)) return (null, $"Sem config.ini em {caminho}.");
        try
        {
            var cfg = ConfigIni.Ler(caminho);
            return Abrir(BancoEconcenter.MontarStringConexao(cfg, new CifradorDpapiTeste(), nomeBanco), nomeBanco);
        }
        catch (Exception ex) when (ex is CryptographicException or ConfigIniException or PlatformNotSupportedException)
        {
            return (null, $"Banco de teste indisponível: {ex.Message}");
        }
    }

    private static (BancoEconcenter?, string) Abrir(string cs, string nomeBanco)
    {
        try
        {
            using (var con = new NpgsqlConnection(cs))
            {
                con.Open();
                using var c = new NpgsqlCommand("SELECT coalesce(max(versao), 0) FROM econ.versao_banco", con);
                var v = Convert.ToInt32(c.ExecuteScalar());
                if (v < BancoEconcenter.VersaoEsperada)
                    return (null, $"Banco {nomeBanco} na versão {v}; rode o Implantador com --banco {nomeBanco}.");
            }
            StringConexao = cs;
            var banco = new BancoEconcenter(cs, "TESTES");
            try { UsuarioId = EntrarAsync(banco, Login, Senha).GetAwaiter().GetResult(); }
            catch (InvalidOperationException ex)
            {
                return (null, $"{ex.Message} Rode tools/implantar-dev.ps1 para criar o usuário dos testes.");
            }
            return (banco, "");
        }
        catch (NpgsqlException ex)
        {
            return (null, $"Banco de teste indisponível: {ex.Message}");
        }
    }

    /// <summary>Mesma cifra do app (DPAPI LocalMachine, mesma entropia de CifradorDpapi).</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private sealed class CifradorDpapiTeste : ICifradorLocal
    {
        private static readonly byte[] Entropia = "Econcenter.config.ini.v1"u8.ToArray();
        public string Cifrar(string t) => Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(t), Entropia, DataProtectionScope.LocalMachine));
        public string Decifrar(string c) => Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(c), Entropia, DataProtectionScope.LocalMachine));
    }
}

/// <summary>[Fact] que é pulado (com o motivo) quando o banco de teste não está disponível.</summary>
public sealed class FatoBancoAttribute : FactAttribute
{
    public FatoBancoAttribute()
    {
        if (BancoTeste.MotivoIndisponivel is { } m) Skip = m;
    }
}
