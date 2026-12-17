using Econcenter.Core.Configuracao;
using Npgsql;

namespace Econcenter.Dados;

/// <summary>
/// Ponto único de acesso ao PostgreSQL do SERVIDOR.
/// Cada conexão aberta já informa ao banco quem é o usuário e a estação,
/// para os triggers preencherem criado_por / atualizado_por / auditoria.
/// </summary>
public sealed class BancoEconcenter : IAsyncDisposable
{
    /// <summary>Versão de estrutura que esta versão do app espera (última migração).</summary>
    public const int VersaoEsperada = 15;

    private readonly NpgsqlDataSource _fonte;
    private long? _usuarioId;

    public string Estacao { get; }

    public BancoEconcenter(ConfigIni cfg, ICifradorLocal cifrador)
        : this(MontarStringConexao(cfg, cifrador), cfg.EstacaoNome) { }

    public BancoEconcenter(string stringConexao, string estacao)
    {
        Estacao = estacao;
        _stringConexao = stringConexao;
        _fonte = NpgsqlDataSource.Create(stringConexao);
        Cofre = new Seguranca.CofreSegredos(new NpgsqlConnectionStringBuilder(stringConexao).Password ?? "");
    }

    /// <summary>Dados da conexão (para o pg_dump da cópia de segurança). Nunca vai para a tela.</summary>
    internal NpgsqlConnectionStringBuilder Conexao() => new(_stringConexao);

    /// <summary>Outra "estação" no mesmo banco (ex.: o celular da Dra. atendido por este computador, Parte 10). Feche com DisposeAsync.</summary>
    public BancoEconcenter ComoEstacao(string estacao) => new(_stringConexao, estacao);

    /// <summary>Cifra os tokens das integrações (chave derivada da senha do app no banco).</summary>
    public Seguranca.CofreSegredos Cofre { get; }

    private readonly string _stringConexao;

    /// <summary>Escuta de tempo real (LISTEN econ_mudancas) com a mesma conexão deste computador.</summary>
    public EscutaMudancas CriarEscuta() => new(_stringConexao, Estacao);

    public static string MontarStringConexao(ConfigIni cfg, ICifradorLocal cifrador, string? banco = null)
    {
        var b = new NpgsqlConnectionStringBuilder
        {
            Host = cfg.ServidorNome,
            Port = cfg.Porta,
            Database = banco ?? cfg.Banco,
            Username = cfg.Usuario,
            Password = cfg.ObterSenha(cifrador),
            ApplicationName = $"Econcenter@{cfg.EstacaoNome}",
            Timeout = 5,
            CommandTimeout = 60,
            SslMode = cfg.Ssl.ToLowerInvariant() switch
            {
                "exigir" or "require" => SslMode.Require,
                "desligado" or "disable" => SslMode.Disable,
                _ => SslMode.Prefer,
            },
            KeepAlive = 30,
        };
        return b.ConnectionString;
    }

    /// <summary>Chamado após o login. A partir daí toda alteração é registrada com este usuário.</summary>
    public void DefinirUsuario(long? usuarioId) => _usuarioId = usuarioId;

    public async Task<NpgsqlConnection> AbrirAsync(CancellationToken ct = default)
    {
        var con = await _fonte.OpenConnectionAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT set_config('econ.usuario_id', @u, false), set_config('econ.estacao', @e, false)", con);
        cmd.Parameters.AddWithValue("u", _usuarioId?.ToString() ?? "");
        cmd.Parameters.AddWithValue("e", Estacao);
        await cmd.ExecuteNonQueryAsync(ct);
        return con;
    }

    public ValueTask DisposeAsync() => _fonte.DisposeAsync();
}

/// <summary>
/// Lançada quando outro computador alterou o mesmo registro antes (versao_linha mudou).
/// A tela deve recarregar e avisar: "Este cadastro foi alterado em outro computador."
/// </summary>
public sealed class ConflitoEdicaoException(string tabela, long id)
    : Exception($"O registro {id} de {tabela} foi alterado em outro computador.")
{
    public string Tabela { get; } = tabela;
    public long Id { get; } = id;
}
