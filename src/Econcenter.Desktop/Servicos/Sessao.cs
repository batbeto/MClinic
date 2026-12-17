using System.IO;
using Econcenter.Core;
using Econcenter.Core.Configuracao;
using Econcenter.Core.Dominio;
using Econcenter.Core.Seguranca;
using Econcenter.Dados;
using Econcenter.Dados.Repositorios;
using Npgsql;

namespace Econcenter.Desktop.Servicos;

/// <summary>Conexão + usuário logado nesta estação.</summary>
public sealed class Sessao(ICifradorLocal cifrador) : IAsyncDisposable
{
    public string CaminhoConfig { get; set; } = ConfigIni.CaminhoPadrao;
    public ConfigIni? Config { get; private set; }
    public BancoEconcenter? Banco { get; private set; }
    public UsuarioLogado? Usuario { get; private set; }
    public PoliticaAcesso Politica { get; private set; } = new();

    /// <summary>Outros computadores onde este usuário também está conectado (aviso no Início).</summary>
    public IReadOnlyList<string> OutrasEstacoes { get; private set; } = [];

    private long? _sessaoId;
    private string? _token;   // V017: código da sessão autenticada pelo banco (só em memória)
    private Timer? _sinal;

    // Login que passou na senha mas precisa criar senha nova antes de entrar.
    private (long Id, string Login)? _trocaPendente;

    public event Action? AoMudar;

    public enum ResultadoLogin { Ok, Invalido, Bloqueado, SemConexao, TrocarSenha }

    /// <summary>Lê o config.ini, cifra a senha na 1ª vez e prepara a conexão.</summary>
    public void Preparar()
    {
        var cfg = ConfigIni.Ler(CaminhoConfig);
        if (cfg.SenhaPrecisaCifrar)
        {
            cfg = cfg.ComSenhaCifrada(cifrador);
            cfg.Salvar(CaminhoConfig);
        }
        Config = cfg;
        Banco = new BancoEconcenter(cfg, cifrador);
    }

    /// <summary>Tenta preparar sem lançar erro (tela de login abrindo).</summary>
    public bool TentarPreparar()
    {
        try { if (Banco is null) Preparar(); return true; }
        catch (Exception ex) when (ex is ConfigIniException or IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException or ArgumentException)
        {
            return false;
        }
    }

    public async Task<ResultadoLogin> EntrarAsync(string login, string senha)
    {
        try
        {
            if (Banco is null) Preparar();
            await using var con = await Banco!.AbrirAsync();
            Politica = PoliticaAcesso.De(await ConfiguracoesRepositorio.ObterAsync(con));

            // V017: a senha é conferida pelo banco. O app deriva a chave PBKDF2 e o banco devolve o código da sessão;
            // tentativas e bloqueio ficam no banco.
            int voltas; string salt;
            await using (var q = new NpgsqlCommand("SELECT iteracoes, salt FROM econ.login_parametros(@l)", con))
            {
                q.Parameters.AddWithValue("l", login.Trim());
                await using var r = await q.ExecuteReaderAsync();
                await r.ReadAsync();
                (voltas, salt) = (r.GetInt32(0), r.GetString(1));
            }
            var chave = HashSenha.DerivarChave(senha, voltas, salt);

            string resultado; long id = 0; long sessaoId = 0; string? token = null; bool trocar = false; DateTime? alteradaEm = null;
            await using (var q = new NpgsqlCommand(
                "SELECT resultado, usuario_id, sessao_id, token, trocar_senha, senha_alterada_em FROM econ.entrar(@l, @c, @e, @v)", con))
            {
                q.Parameters.AddWithValue("l", login.Trim());
                q.Parameters.AddWithValue("c", chave);
                q.Parameters.AddWithValue("e", Banco.Estacao);
                q.Parameters.AddWithValue("v", typeof(Sessao).Assembly.GetName().Version?.ToString(3) ?? "");
                await using var r = await q.ExecuteReaderAsync();
                await r.ReadAsync();
                resultado = r.GetString(0);
                if (resultado == "ok")
                    (id, sessaoId, token, trocar, alteradaEm) = (r.GetInt64(1), r.GetInt64(2), r.GetString(3), r.GetBoolean(4), r.DataHora(5));
            }
            if (resultado == "bloqueado") return ResultadoLogin.Bloqueado;
            if (resultado != "ok") return ResultadoLogin.Invalido;

            _token = token;
            _sessaoId = sessaoId;
            Banco.DefinirSessao(token);
            Banco.DefinirUsuario(id);

            var vencida = Politica.SenhaVencida(alteradaEm is null ? null : new DateTimeOffset(alteradaEm.Value, TimeSpan.Zero), DateTimeOffset.UtcNow);
            if (trocar || vencida)
            {
                _trocaPendente = (id, login);
                return ResultadoLogin.TrocarSenha;
            }

            await FinalizarLoginAsync(id, login);
            return ResultadoLogin.Ok;
        }
        catch (Exception ex) when (EhFalhaConexao(ex))
        {
            return ResultadoLogin.SemConexao;
        }
    }

    public string MotivoTroca => _trocaPendente is null ? "" : "Crie uma senha só sua para continuar.";

    /// <summary>Conclui o login depois de a pessoa criar a senha nova. Retorna a mensagem de erro, ou null.</summary>
    public async Task<string?> ConcluirTrocaSenhaAsync(string nova, string confirmacao)
    {
        if (_trocaPendente is not { } p) return "Entre de novo com o seu usuário.";
        if (RegrasUsuarios.ValidarSenha(nova, Politica.SenhaMinima) is { } erro) return erro;
        if (nova != confirmacao) return "As duas senhas não são iguais.";
        try
        {
            await using (var con = await Banco!.AbrirAsync())   // conexão já ligada à sessão de quem entrou
                await UsuariosRepositorio.TrocarPropriaSenhaAsync(con, p.Id, nova);
            _trocaPendente = null;
            await FinalizarLoginAsync(p.Id, p.Login);
            return null;
        }
        catch (Exception ex) when (EhFalhaConexao(ex))
        {
            return ResultadoTeste.MensagemSimples;
        }
    }

    public void CancelarTroca()
    {
        _trocaPendente = null;
        _ = SairDoBancoAsync();
    }

    /// <summary>Encerra a sessão no banco (V017) e desliga as conexões deste computador.</summary>
    private async Task SairDoBancoAsync()
    {
        try
        {
            if (Banco is not null && _token is not null)
            {
                await using var con = await Banco.AbrirAsync();
                await using var c = new NpgsqlCommand("SELECT econ.sair()", con);
                await c.ExecuteNonQueryAsync();
            }
        }
        catch (Exception ex) when (EhFalhaConexao(ex) || ex is RegraNegocioException) { /* fechando: não atrapalha */ }
        finally
        {
            _token = null;
            _sessaoId = null;
            Banco?.DefinirSessao(null);
            Banco?.DefinirUsuario(null);
        }
    }

    private async Task FinalizarLoginAsync(long id, string login)
    {
        await using var con = await Banco!.AbrirAsync();   // conexão já ligada à sessão autenticada

        string codigo, nome, perfilNome; long perfilId;
        await using (var q = new NpgsqlCommand("""
            SELECT u.codigo, u.nome, u.perfil_id, p.nome FROM econ.usuarios u JOIN econ.perfis p ON p.id = u.perfil_id WHERE u.id = @id
            """, con))
        {
            q.Parameters.AddWithValue("id", id);
            await using var r = await q.ExecuteReaderAsync();
            await r.ReadAsync();
            (codigo, nome, perfilId, perfilNome) = (r.GetString(0), r.GetString(1), r.GetInt64(2), r.GetString(3));
        }

        var perms = await CarregarPermissoesAsync(con, perfilId);

        OutrasEstacoes = Politica.AvisarSessaoDupla
            ? await EstacoesRepositorio.OutrasEstacoesDoUsuarioAsync(con, id, _sessaoId.Value)
            : [];

        Usuario = new UsuarioLogado(id, codigo, nome, perfilId, perfilNome, perms, Banco.Estacao);
        IniciarSinal();
        AoMudar?.Invoke();
    }

    /// <summary>Relê as permissões do perfil (vale "a partir da próxima tela que cada pessoa abrir").</summary>
    public async Task AtualizarPermissoesAsync()
    {
        if (Usuario is null || Banco is null) return;
        try
        {
            await using var con = await Banco.AbrirAsync();
            var perms = await CarregarPermissoesAsync(con, Usuario.PerfilId);
            if (!perms.SetEquals(Usuario.Permissoes))
            {
                Usuario = Usuario with { Permissoes = perms };
                AoMudar?.Invoke();
            }
        }
        catch (Exception ex) when (EhFalhaConexao(ex)) { /* mantém as permissões que já tinha */ }
    }

    private static async Task<HashSet<string>> CarregarPermissoesAsync(NpgsqlConnection con, long perfilId)
    {
        var perms = new HashSet<string>();
        await using var p = new NpgsqlCommand(
            "SELECT permissao_chave FROM econ.perfil_permissoes WHERE perfil_id = @p AND permitido", con);
        p.Parameters.AddWithValue("p", perfilId);
        await using var r = await p.ExecuteReaderAsync();
        while (await r.ReadAsync()) perms.Add(r.GetString(0));
        return perms;
    }

    /// <summary>A cada minuto avisa o banco que este computador continua conectado.</summary>
    private void IniciarSinal()
    {
        _sinal?.Dispose();
        _sinal = new Timer(async _ =>
        {
            try { if (Banco is not null && _sessaoId is { } s) await EstacoesRepositorio.SinalAsync(Banco, s); }
            catch { /* rede caiu: tenta de novo no próximo minuto */ }
        }, null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
    }

    public Task<ResultadoTeste> TestarConexaoAsync() => TesteConexaoBanco.ExecutarAsync(CaminhoConfig, cifrador);

    // ------------------------------------------------------------------
    // Conexão com o banco (senha técnica no login e Configurações → Conexão)
    // ------------------------------------------------------------------

    /// <summary>Confere a senha técnica do [Tecnico] do config.ini (funciona com o banco fora do ar).</summary>
    public bool ConferirSenhaTecnica(string senha)
    {
        try { return HashSenha.Conferir(senha, ConfigIni.Ler(CaminhoConfig).SenhaTecnicaHash); }
        catch (ConfigIniException) { return false; }
    }

    /// <summary>Config atual para editar na tela (a senha nunca vai para a tela).</summary>
    public ConfigIni? LerConfigParaEditar()
    {
        try { return ConfigIni.Ler(CaminhoConfig); }
        catch (ConfigIniException) { return null; }
    }

    /// <summary>
    /// Testa uma conexão ainda não salva (passos 2 a 5). <paramref name="novaSenha"/> vazia = mantém a senha atual.
    /// </summary>
    public async Task<ResultadoTeste> TestarConfigAsync(ConfigIni cfg, string? novaSenha)
    {
        var c = ComSenha(cfg, novaSenha);
        var etapas = new List<ResultadoEtapa> { new(EtapaTeste.LerConfig, "Ler o config.ini", true) };
        var (e2, ips) = await Core.Conexao.TesteRede.EncontrarServidorAsync(c);
        etapas.Add(e2);
        if (!e2.Ok) return new(etapas);
        var e3 = await Core.Conexao.TesteRede.AbrirPortaAsync(c, ips);
        etapas.Add(e3);
        if (!e3.Ok) return new(etapas);
        etapas.AddRange(await TesteConexaoBanco.AutenticarEVerificarAsync(c, cifrador));
        return new(etapas);
    }

    /// <summary>Grava o config.ini deste computador (senha cifrada com DPAPI) e reconecta.</summary>
    public async Task SalvarConfigAsync(ConfigIni cfg, string? novaSenha)
    {
        var c = ComSenha(cfg, novaSenha);
        if (c.SenhaPrecisaCifrar) c = c.ComSenhaCifrada(cifrador);
        c.Salvar(CaminhoConfig);
        if (Banco is not null) await Banco.DisposeAsync();
        Banco = null;
        Config = null;
        Preparar();
        if (Usuario is not null)
        {
            Banco!.DefinirSessao(_token);
            Banco.DefinirUsuario(Usuario.Id);
        }
    }

    /// <summary>
    /// config.ini para outro computador: a senha vai como "texto:" porque a cifra DPAPI só vale nesta máquina;
    /// o outro computador cifra no primeiro uso. Retorna o caminho do arquivo.
    /// </summary>
    public string GerarConfigParaOutro(ConfigIni cfg, string? novaSenha, string estacao)
    {
        var c = ComSenha(cfg, novaSenha);
        var senha = c.ObterSenha(cifrador);
        var outro = c with { EstacaoNome = estacao.Trim().ToUpperInvariant(), SenhaArmazenada = ConfigIni.PrefixoTexto + senha };
        var pasta = Path.Combine(Path.GetDirectoryName(CaminhoConfig)!, "Instaladores");
        var arquivo = Path.Combine(pasta, $"config-{outro.EstacaoNome}.ini");
        outro.Salvar(arquivo);
        return arquivo;
    }

    private ConfigIni ComSenha(ConfigIni cfg, string? novaSenha)
    {
        if (!string.IsNullOrEmpty(novaSenha)) return cfg with { SenhaArmazenada = ConfigIni.PrefixoTexto + novaSenha };
        // mantém a senha do arquivo atual
        var atual = LerConfigParaEditar();
        return cfg with { SenhaArmazenada = atual?.SenhaArmazenada ?? cfg.SenhaArmazenada };
    }

    public async Task EncerrarAsync()
    {
        _sinal?.Dispose();
        if (Banco is null || _sessaoId is null) return;
        await SairDoBancoAsync();
    }

    public static bool EhFalhaConexao(Exception ex) =>
        ex is NpgsqlException or ConfigIniException or TimeoutException or System.Net.Sockets.SocketException
           or System.Security.Cryptography.CryptographicException;

    public async ValueTask DisposeAsync()
    {
        _sinal?.Dispose();
        if (Banco is not null) await Banco.DisposeAsync();
    }
}
