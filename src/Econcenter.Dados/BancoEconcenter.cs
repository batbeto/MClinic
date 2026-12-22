using Econcenter.Core.Configuracao;
using Econcenter.Core.Seguranca;
using Econcenter.Dados.Seguranca;
using Npgsql;
using NpgsqlTypes;

namespace Econcenter.Dados;

/// <summary>
/// Ponto único de acesso ao PostgreSQL do SERVIDOR.
/// Cada conexão aberta já informa ao banco quem é o usuário e a estação,
/// para os triggers preencherem criado_por / atualizado_por / auditoria.
/// </summary>
public sealed class BancoEconcenter : IAsyncDisposable
{
    /// <summary>Versão de estrutura que esta versão do app espera (última migração).</summary>
    public const int VersaoEsperada = 22;

    private readonly NpgsqlDataSource _fonte;
    private long? _usuarioId;
    // V017: código da sessão autenticada pelo banco (econ.entrar), compartilhado com as "estações" derivadas (celular)
    private readonly SessaoDoBanco _sessao;
    private long? _celularId;

    private sealed class SessaoDoBanco
    {
        public string? Token;
        public bool JaUsou;   // depois do primeiro login, toda conexão (re)liga ou desliga a sessão: o pool reaproveita conexões
        // V020: credencial deste computador (id no banco + segredo). Sem ela o código da sessão não liga conexão nenhuma.
        public IGuardaDispositivo Guarda = new GuardaDispositivoMemoria();
        public (long Id, byte[] Segredo)? Dispositivo;
        // V022: chave da senha de quem acabou de entrar, só até concluir o login (troca de senha pede prova da atual)
        public byte[]? ChaveLogin;
    }

    /// <summary>Resultado de <see cref="EntrarAsync"/>: "ok", "invalido" ou "bloqueado".</summary>
    public sealed record ResultadoEntrada(string Resultado, long UsuarioId, long SessaoId, string? Token, bool TrocarSenha, DateTime? SenhaAlteradaEm);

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
            // V022: sempre cifrada e com o servidor conferido (certificado da autoridade da clínica + nome do servidor).
            // O valor SSL antigo do config.ini é ignorado: não há como desligar nem aceitar certificado qualquer.
            SslMode = SslMode.VerifyFull,
            RootCertificate = cfg.CaminhoCertificado(),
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

    /// <summary>Onde este computador guarda a credencial dele (V020). Padrão: só na memória (cada instância = um computador).</summary>
    public void UsarGuardaDispositivo(IGuardaDispositivo guarda) => _sessao.Guarda = guarda;

    /// <summary>
    /// V020 — login por desafio e resposta. O banco manda um desafio de uso único preso a esta conexão; o app responde
    /// com a chave PBKDF2 misturada ao desafio (nunca a chave em si) e com a prova do computador (ou, na 1ª vez, registra
    /// o computador). Se o computador foi revogado, registra um novo e tenta uma vez mais com a mesma senha.
    /// </summary>
    public async Task<ResultadoEntrada> EntrarAsync(string login, string senha, string? versaoApp = null, CancellationToken ct = default)
    {
        login = (login ?? "").Trim();
        if (_sessao.Token is not null) DefinirSessao(null);   // quem estava neste computador sai antes
        byte[]? chave = null;
        for (var tentativa = 0; ; tentativa++)
        {
            await using var con = await AbrirAsync(ct);
            int voltas; string salt; byte[] desafio;
            await using (var q = new NpgsqlCommand("SELECT p.iteracoes, p.salt, econ.desafio() FROM econ.login_parametros(@l) p", con))
            {
                q.Parameters.AddWithValue("l", login);
                await using var r = await q.ExecuteReaderAsync(ct);
                await r.ReadAsync(ct);
                (voltas, salt, desafio) = (r.GetInt32(0), r.GetString(1), r.GetFieldValue<byte[]>(2));
            }
            chave ??= HashSenha.DerivarChaveBytes(senha, voltas, salt);
            var disp = _sessao.Guarda.Ler();
            var novo = disp is null ? ProvaDesafio.NovoSegredo() : null;

            await using var e = new NpgsqlCommand("""
                SELECT resultado, usuario_id, sessao_id, token, trocar_senha, senha_alterada_em, dispositivo_id
                  FROM econ.entrar(@l, @p, @e, @v, @d, @pd, @vn)
                """, con);
            e.Parameters.AddWithValue("l", login);
            e.Parameters.AddWithValue("p", ProvaDesafio.Calcular(chave, ProvaDesafio.Login, desafio));
            e.Parameters.AddWithValue("e", Estacao);
            e.Parameters.Add(new NpgsqlParameter("v", NpgsqlDbType.Text) { Value = (object?)versaoApp ?? DBNull.Value });
            e.Parameters.Add(new NpgsqlParameter("d", NpgsqlDbType.Bigint) { Value = disp is { } d1 ? d1.Id : DBNull.Value });
            e.Parameters.Add(new NpgsqlParameter("pd", NpgsqlDbType.Bytea)
                { Value = disp is { } d2 ? ProvaDesafio.Calcular(d2.Segredo, ProvaDesafio.Dispositivo, desafio) : DBNull.Value });
            e.Parameters.Add(new NpgsqlParameter("vn", NpgsqlDbType.Bytea) { Value = novo is null ? DBNull.Value : ProvaDesafio.Verificador(novo) });
            await using var rr = await e.ExecuteReaderAsync(ct);
            await rr.ReadAsync(ct);
            var resultado = rr.GetString(0);
            if (resultado == "dispositivo_invalido" && disp is not null && tentativa == 0)
            {
                _sessao.Guarda.Esquecer();   // computador revogado (ou credencial que não confere): registra um novo
                continue;
            }
            if (resultado != "ok")
                return new ResultadoEntrada(resultado == "bloqueado" ? "bloqueado" : "invalido", 0, 0, null, false, null);

            var (id, sessaoId, token) = (rr.GetInt64(1), rr.GetInt64(2), rr.GetString(3));
            var trocar = rr.GetBoolean(4);
            DateTime? alterada = rr.IsDBNull(5) ? null : rr.GetDateTime(5);
            var dispId = rr.GetInt64(6);
            if (novo is not null)
            {
                // sem permissão de gravar a credencial, o login segue; na próxima vez o computador se registra de novo
                try { _sessao.Guarda.Gravar(dispId, novo); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            _sessao.Dispositivo = (dispId, novo ?? disp!.Value.Segredo);
            _sessao.ChaveLogin = chave;
            DefinirSessao(token);
            DefinirUsuario(id);
            return new ResultadoEntrada("ok", id, sessaoId, token, trocar, alterada);
        }
    }

    /// <summary>Apaga da memória a chave da senha usada no login (chamar ao concluir a entrada).</summary>
    public void EsquecerChaveLogin()
    {
        if (_sessao.ChaveLogin is { } k) System.Security.Cryptography.CryptographicOperations.ZeroMemory(k);
        _sessao.ChaveLogin = null;
    }

    /// <summary>
    /// V022 — a própria pessoa troca a senha. O banco exige a prova da senha atual (desafio e resposta), exceto logo depois
    /// de entrar com senha provisória. <paramref name="senhaAtual"/> null = usa a chave do login que acabou de acontecer.
    /// </summary>
    public async Task TrocarMinhaSenhaAsync(string novaSenha, string? senhaAtual = null, CancellationToken ct = default)
    {
        await using var con = await AbrirAsync(ct);
        byte[] desafio; int voltas; string salt;
        await using (var q = new NpgsqlCommand(
            "SELECT p.iteracoes, p.salt, econ.desafio() FROM econ.usuarios u, econ.login_parametros(u.login) p WHERE u.id = econ.usuario_atual()", con))
        await using (var r = await q.ExecuteReaderAsync(ct))
        {
            if (!await r.ReadAsync(ct)) throw new Core.Dominio.RegraNegocioException("Entre no sistema para trocar a sua senha.");
            (voltas, salt, desafio) = (r.GetInt32(0), r.GetString(1), r.GetFieldValue<byte[]>(2));
        }
        var chave = senhaAtual is null ? _sessao.ChaveLogin : HashSenha.DerivarChaveBytes(senhaAtual, voltas, salt);
        await using var t = new NpgsqlCommand("SELECT econ.trocar_minha_senha(@h, @p)", con);
        t.Parameters.AddWithValue("h", HashSenha.GerarParaBanco(novaSenha));
        t.Parameters.Add(new NpgsqlParameter("p", NpgsqlDbType.Bytea)
            { Value = chave is null ? DBNull.Value : ProvaDesafio.Calcular(chave, ProvaDesafio.Troca, desafio) });
        await t.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Esta "estação" atende um celular pareado: as conexões agem como o dono do celular (V017, econ.usar_sessao_celular).</summary>
    public void DefinirCelular(long? celularId) => _celularId = celularId;

    public async Task<NpgsqlConnection> AbrirAsync(CancellationToken ct = default)
    {
        try
        {
            return await AbrirUmaVezAsync(ct);
        }
        catch (NpgsqlException ex) when (ex is PostgresException { SqlState: "57P01" or "57P02" or "57P03" } or { InnerException: IOException })
        {
            // V022: conexão do pool derrubada pelo servidor (revogação de computador, reinício): descarta o pool e tenta 1 vez
            _fonte.Clear();
            return await AbrirUmaVezAsync(ct);
        }
    }

    private async Task<NpgsqlConnection> AbrirUmaVezAsync(CancellationToken ct)
    {
        var con = await _fonte.OpenConnectionAsync(ct);
        try
        {
            var ligar = _sessao.JaUsou || _celularId is not null;
            await using var cmd = new NpgsqlCommand(
                "SELECT set_config('econ.usuario_id', @u, false), set_config('econ.estacao', @e, false)"
                + (ligar ? ", s.usuario_id, s.desafio FROM econ.usar_sessao(@t, @c) s" : ""), con);
            cmd.Parameters.AddWithValue("u", _usuarioId?.ToString() ?? "");
            cmd.Parameters.AddWithValue("e", Estacao);
            if (ligar)
            {
                cmd.Parameters.Add(new NpgsqlParameter("t", NpgsqlDbType.Text) { Value = (object?)_sessao.Token ?? DBNull.Value });
                cmd.Parameters.Add(new NpgsqlParameter("c", NpgsqlDbType.Bigint) { Value = (object?)_celularId ?? DBNull.Value });
            }
            long? usuario = null;
            byte[]? desafio = null;
            await using (var r = await cmd.ExecuteReaderAsync(ct))
            {
                await r.ReadAsync(ct);
                if (ligar)
                {
                    usuario = r.IsDBNull(2) ? null : r.GetInt64(2);
                    desafio = r.IsDBNull(3) ? null : r.GetFieldValue<byte[]>(3);
                }
            }
            // V020: conexão nova (ou que estava com outra sessão) prova que é este computador, respondendo ao desafio dela
            if (ligar && (_sessao.Token is not null || _celularId is not null) && usuario is null)
            {
                object? provado = null;
                // duas tentativas: a 2ª com desafio novo (V021: duas conexões na mesma faixa de desafios podem recusar a 1ª)
                for (var tentativa = 0; tentativa < 2 && provado is not long; tentativa++)
                {
                    if (_sessao.Token is null || _sessao.Dispositivo is not { } d) break;
                    if (tentativa > 0)
                        await using (var nd = new NpgsqlCommand("SELECT econ.desafio()", con))
                            desafio = (byte[]?)await nd.ExecuteScalarAsync(ct);
                    if (desafio is not { Length: ProvaDesafio.Tamanho }) break;
                    await using var p = new NpgsqlCommand("SELECT econ.provar_sessao(@t, @c, @p)", con);
                    p.Parameters.Add(new NpgsqlParameter("t", NpgsqlDbType.Text) { Value = _sessao.Token });
                    p.Parameters.Add(new NpgsqlParameter("c", NpgsqlDbType.Bigint) { Value = (object?)_celularId ?? DBNull.Value });
                    p.Parameters.AddWithValue("p", ProvaDesafio.Calcular(d.Segredo, ProvaDesafio.Dispositivo, desafio));
                    provado = await p.ExecuteScalarAsync(ct);
                }
                if (provado is not long)
                    throw new Core.Dominio.RegraNegocioException("Sua sessão foi encerrada. Feche o programa e entre de novo.");
            }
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
