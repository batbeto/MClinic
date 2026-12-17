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
    public const int VersaoEsperada = 19;

    private readonly NpgsqlDataSource _fonte;
    private long? _usuarioId;
    // V017: código da sessão autenticada pelo banco (econ.entrar), compartilhado com as "estações" derivadas (celular)
    private readonly SessaoDoBanco _sessao;
    private long? _celularId;

    private sealed class SessaoDoBanco
    {
        public string? Token;
        public bool JaUsou;   // depois do primeiro login, toda conexão (re)liga ou desliga a sessão: o pool reaproveita conexões
    }

    public string Estacao { get; }

    public BancoEconcenter(ConfigIni cfg, ICifradorLocal cifrador)
        : this(MontarStringConexao(cfg, cifrador), cfg.EstacaoNome) { }

    public BancoEconcenter(string stringConexao, string estacao) : this(stringConexao, estacao, new SessaoDoBanco()) { }

    private BancoEconcenter(string stringConexao, string estacao, SessaoDoBanco sessao)
    {
        _sessao = sessao;
        Estacao = estacao;
        _stringConexao = stringConexao;
        _fonte = NpgsqlDataSource.Create(stringConexao);
        Cofre = new Seguranca.CofreSegredos(new NpgsqlConnectionStringBuilder(stringConexao).Password ?? "");
    }

    /// <summary>Dados da conexão (para o pg_dump da cópia de segurança). Nunca vai para a tela.</summary>
    internal NpgsqlConnectionStringBuilder Conexao() => new(_stringConexao);

    /// <summary>Outra "estação" no mesmo banco (ex.: o celular da Dra. atendido por este computador, Parte 10). Feche com DisposeAsync.</summary>
    public BancoEconcenter ComoEstacao(string estacao) => new(_stringConexao, estacao, _sessao);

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

    /// <summary>Quem entrou neste computador (o banco confere pela sessão; aqui serve para a ponte do celular e a tela).</summary>
    public long? UsuarioId => _usuarioId;

    /// <summary>
    /// Código da sessão que econ.entrar devolveu (V017). A partir daí cada conexão é ligada a ela no banco, e só ela
    /// diz quem está agindo (o econ.usuario_id do app virou só informativo). null = sair.
    /// </summary>
    public void DefinirSessao(string? token)
    {
        _sessao.Token = token;
        _sessao.JaUsou = true;
    }

    /// <summary>Esta "estação" atende um celular pareado: as conexões agem como o dono do celular (V017, econ.usar_sessao_celular).</summary>
    public void DefinirCelular(long? celularId) => _celularId = celularId;

    public async Task<NpgsqlConnection> AbrirAsync(CancellationToken ct = default)
    {
        var con = await _fonte.OpenConnectionAsync(ct);
        var ligar = _sessao.JaUsou || _celularId is not null;
        await using var cmd = new NpgsqlCommand(
            "SELECT set_config('econ.usuario_id', @u, false), set_config('econ.estacao', @e, false)"
            + (!ligar ? "" : _celularId is null ? ", econ.usar_sessao(@t)" : ", econ.usar_sessao_celular(@t, @c)"), con);
        cmd.Parameters.AddWithValue("u", _usuarioId?.ToString() ?? "");
        cmd.Parameters.AddWithValue("e", Estacao);
        if (ligar)
        {
            cmd.Parameters.AddWithValue("t", (object?)_sessao.Token ?? DBNull.Value);
            if (_celularId is { } cel) cmd.Parameters.AddWithValue("c", cel);
        }
        try
        {
            await using var r = await cmd.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            if (ligar && (_sessao.Token is not null || _celularId is not null) && r.IsDBNull(2))
                throw new Core.Dominio.RegraNegocioException("Sua sessão foi encerrada. Feche o programa e entre de novo.");
        }
        catch
        {
            await con.DisposeAsync();
            throw;
        }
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
