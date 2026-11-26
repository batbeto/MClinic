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

            long id; string hash; int falhas; DateTime? bloqueadoAte, alteradaEm; bool ativo, trocar;
            await using (var q = new NpgsqlCommand("""
                SELECT u.id, coalesce(u.senha_hash, ''), u.tentativas_falhas, u.bloqueado_ate, u.ativo, u.trocar_senha, u.senha_alterada_em
                  FROM econ.usuarios u
                 WHERE lower(u.login) = lower(@l)
                """, con))
            {
                q.Parameters.AddWithValue("l", login.Trim());
                await using var r = await q.ExecuteReaderAsync();
                if (!await r.ReadAsync())
                {
                    await RegistrarTentativaAsync(con, login, false, "login_inexistente");
                    return ResultadoLogin.Invalido;
                }
                (id, hash, falhas, bloqueadoAte, ativo, trocar, alteradaEm) =
                    (r.GetInt64(0), r.GetString(1), r.GetInt32(2), r.DataHora(3), r.GetBoolean(4), r.GetBoolean(5), r.DataHora(6));
            }

            if (!ativo) { await RegistrarTentativaAsync(con, login, false, "inativo"); return ResultadoLogin.Invalido; }
            if (bloqueadoAte > DateTime.UtcNow) { await RegistrarTentativaAsync(con, login, false, "bloqueado"); return ResultadoLogin.Bloqueado; }

            if (!HashSenha.Conferir(senha, hash))
            {
                // N erros seguidos = bloqueio (Usuários → Segurança; padrão 5 erros / 15 minutos)
                await using var up = new NpgsqlCommand("""
                    UPDATE econ.usuarios SET tentativas_falhas = tentativas_falhas + 1,
                           bloqueado_ate = CASE WHEN tentativas_falhas + 1 >= @max THEN now() + make_interval(mins => @min) END
                     WHERE id = @id
                    """, con);
                up.Parameters.AddWithValue("id", id);
                up.Parameters.AddWithValue("max", Politica.TentativasBloqueio);
                up.Parameters.AddWithValue("min", Politica.BloqueioMinutos);
                await up.ExecuteNonQueryAsync();
                await RegistrarTentativaAsync(con, login, false, "senha_incorreta");
                return falhas + 1 >= Politica.TentativasBloqueio ? ResultadoLogin.Bloqueado : ResultadoLogin.Invalido;
            }

            var vencida = Politica.SenhaVencida(alteradaEm is null ? null : new DateTimeOffset(alteradaEm.Value, TimeSpan.Zero), DateTimeOffset.UtcNow);
            if (trocar || vencida)
            {
                _trocaPendente = (id, login);
                await RegistrarTentativaAsync(con, login, true, vencida ? "senha_vencida" : "trocar_senha");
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
            Banco!.DefinirUsuario(p.Id);
            await using (var con = await Banco.AbrirAsync())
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
        Banco?.DefinirUsuario(null);
    }

    private async Task FinalizarLoginAsync(long id, string login)
    {
        Banco!.DefinirUsuario(id);
        await using var con = await Banco.AbrirAsync();   // conexão já com o usuário definido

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
        await using (var s = new NpgsqlCommand("""
            WITH upd AS (
                UPDATE econ.estacoes SET ultimo_acesso_em = now(), versao_app = @ver WHERE upper(nome_pc) = upper(@e) RETURNING id),
            ins AS (   -- sem ON CONFLICT para não "pular" números da sequence
                INSERT INTO econ.estacoes (nome_pc, ultimo_acesso_em, versao_app)
                SELECT @e, now(), @ver WHERE NOT EXISTS (SELECT 1 FROM upd) RETURNING id),
            est AS (SELECT id FROM upd UNION ALL SELECT id FROM ins),
            u AS (UPDATE econ.usuarios SET tentativas_falhas = 0, bloqueado_ate = NULL, ultimo_acesso_em = now()
                   WHERE id = @u)
            INSERT INTO econ.sessoes (usuario_id, estacao_id) SELECT @u, id FROM est RETURNING id
            """, con))
        {
            s.Parameters.AddWithValue("e", Banco.Estacao);
            s.Parameters.AddWithValue("u", id);
            s.Parameters.AddWithValue("ver", typeof(Sessao).Assembly.GetName().Version?.ToString(3) ?? "");
            _sessaoId = (long)(await s.ExecuteScalarAsync())!;
        }
        await RegistrarTentativaAsync(con, login, true, null);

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
        if (Usuario is not null) Banco!.DefinirUsuario(Usuario.Id);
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
        await using var con = await Banco.AbrirAsync();
        await using var c = new NpgsqlCommand("UPDATE econ.sessoes SET encerrada_em = now() WHERE id = @id", con);
        c.Parameters.AddWithValue("id", _sessaoId.Value);
        await c.ExecuteNonQueryAsync();
        _sessaoId = null;
    }

    public static bool EhFalhaConexao(Exception ex) =>
        ex is NpgsqlException or ConfigIniException or TimeoutException or System.Net.Sockets.SocketException
           or System.Security.Cryptography.CryptographicException;

    private static async Task RegistrarTentativaAsync(NpgsqlConnection con, string login, bool ok, string? motivo)
    {
        await using var c = new NpgsqlCommand(
            "INSERT INTO econ.tentativas_login (login, estacao, sucesso, motivo) VALUES (@l, current_setting('econ.estacao', true), @s, @m)", con);
        c.Parameters.AddWithValue("l", login);
        c.Parameters.AddWithValue("s", ok);
        c.Parameters.AddWithValue("m", (object?)motivo ?? DBNull.Value);
        await c.ExecuteNonQueryAsync();
    }

    public async ValueTask DisposeAsync()
    {
        _sinal?.Dispose();
        if (Banco is not null) await Banco.DisposeAsync();
    }
}
