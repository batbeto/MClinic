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
/// </summary>
public static class BancoTeste
{
    private static readonly Lazy<(BancoEconcenter? Banco, string Motivo)> Instancia = new(Criar);

    public static BancoEconcenter Banco => Instancia.Value.Banco ?? throw new InvalidOperationException(Instancia.Value.Motivo);
    public static string? MotivoIndisponivel => Instancia.Value.Banco is null ? Instancia.Value.Motivo : null;

    /// <summary>String de conexão do banco de teste (para simular outro computador).</summary>
    public static string StringConexao { get; private set; } = "";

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
            banco.DefinirUsuario(0);   // administrador do banco de teste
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
