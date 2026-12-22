using Econcenter.Core.Dominio;
using Econcenter.Core.Seguranca;
using Npgsql;

namespace Econcenter.Dados.Repositorios;

public sealed record UsuarioLista(long Id, string Codigo, string Nome, string Login, long PerfilId, string PerfilNome,
                                  bool Ativo, bool Bloqueado, bool TrocarSenha, DateTime? UltimoAcesso, string? UltimaEstacao,
                                  int VersaoLinha);

public sealed record Perfil(long Id, string Codigo, string Nome, string? Descricao, bool Fixo, bool Ativo, int VersaoLinha,
                            int UsuariosAtivos);

public sealed record PermissaoInfo(string Chave, string Grupo, string Descricao, int Ordem);

public sealed record EstacaoConectada(string Computador, string Usuario, string Perfil, DateTime Desde, long SessaoId);

/// <summary>Usuários → Usuários. Só o administrador usa.</summary>
public static class UsuariosRepositorio
{
    public static async Task<List<UsuarioLista>> ListarAsync(BancoEconcenter banco, bool incluirDesativados, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT u.id, u.codigo, u.nome, u.login, u.perfil_id, p.nome, u.ativo,
                   coalesce(u.bloqueado_ate > now(), false), u.trocar_senha, u.ultimo_acesso_em, ult.nome_pc, u.versao_linha
              FROM econ.usuarios u
              JOIN econ.perfis p ON p.id = u.perfil_id
              LEFT JOIN LATERAL (
                    SELECT e.nome_pc FROM econ.sessoes s JOIN econ.estacoes e ON e.id = s.estacao_id
                     WHERE s.usuario_id = u.id ORDER BY s.iniciada_em DESC LIMIT 1) ult ON true
             WHERE @todos OR u.ativo
             ORDER BY u.ativo DESC, u.id
            """, ("todos", incluirDesativados));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<UsuarioLista>();
        while (await r.ReadAsync(ct))
            l.Add(new(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetInt64(4), r.GetString(5), r.GetBoolean(6),
                      r.GetBoolean(7), r.GetBoolean(8), r.DataHora(9), r.Texto(10), r.GetInt32(11)));
        return l;
    }

    public static async Task<int> AdministradoresAtivosAsync(BancoEconcenter banco, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        return (int)(await Sql.ScalarAsync<long>(con, null,
            "SELECT count(*) FROM econ.usuarios WHERE ativo AND perfil_id = @p", ct, ("p", Permissoes.PerfilAdministradorId)));
    }

    /// <summary>Cria o usuário com senha provisória (troca no 1º acesso). Retorna o código USR-.</summary>
    public static async Task<string> InserirAsync(BancoEconcenter banco, string nome, string login, long perfilId, string senhaProvisoria,
                                                  int senhaMinima, CancellationToken ct = default)
    {
        Validar(nome, login);
        if (RegrasUsuarios.ValidarSenha(senhaProvisoria, senhaMinima) is { } erroSenha) throw new RegraNegocioException(erroSenha);
        await using var con = await banco.AbrirAsync(ct);
        await GarantirLoginLivreAsync(con, login, null, ct);
        await GarantirPerfilAtivoAsync(con, perfilId, ct);
        try
        {
            // V022: só pela função do banco (cfg_users, troca obrigatória e resumo conferidos lá)
            var id = (await Sql.ScalarAsync<long?>(con, null, "SELECT econ.criar_usuario(@n, @l, @s, @p)", ct, ("n", nome.Trim()), ("l", RegrasUsuarios.NormalizarLogin(login)), ("s", HashSenha.GerarParaBanco(senhaProvisoria)),
                ("p", perfilId)))!.Value;
            return (await Sql.ScalarAsync<string>(con, null, "SELECT codigo FROM econ.usuarios WHERE id = @id", ct, ("id", id)))!;
        }
        catch (PostgresException ex) when (Sql.EhUnico(ex))
        {
            throw new RegraNegocioException(LoginEmUso);
        }
    }

    public static async Task<int> AtualizarAsync(BancoEconcenter banco, UsuarioLista atual, string nome, string login, long perfilId,
                                                 CancellationToken ct = default)
    {
        Validar(nome, login);
        var admins = await AdministradoresAtivosAsync(banco, ct);
        if (!RegrasUsuarios.PodeTrocarPerfil(atual.Id, atual.PerfilId, perfilId, admins, out var motivo))
            throw new RegraNegocioException(motivo);
        await using var con = await banco.AbrirAsync(ct);
        await GarantirLoginLivreAsync(con, login, atual.Id, ct);
        if (perfilId != atual.PerfilId) await GarantirPerfilAtivoAsync(con, perfilId, ct);
        try
        {
            var nova = await Sql.ScalarAsync<int?>(con, null, """
                UPDATE econ.usuarios SET nome = @n, login = @l, perfil_id = @p
                 WHERE id = @id AND versao_linha = @v RETURNING versao_linha
                """, ct, ("n", nome.Trim()), ("l", RegrasUsuarios.NormalizarLogin(login)), ("p", perfilId), ("id", atual.Id),
                ("v", atual.VersaoLinha));
            return nova ?? throw new ConflitoEdicaoException("usuarios", atual.Id);
        }
        catch (PostgresException ex) when (Sql.EhUnico(ex))
        {
            throw new RegraNegocioException(LoginEmUso);
        }
    }

    /// <summary>"Nova senha": senha provisória, troca obrigatória na próxima entrada e desbloqueio da conta.</summary>
    public static async Task<int> DefinirSenhaProvisoriaAsync(BancoEconcenter banco, long id, int versao, string senhaProvisoria,
                                                              CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        // V021: senha e desbloqueio só pela função do banco (confere cfg_users e zera o contador de erros)
        var nova = await Sql.ScalarAsync<int?>(con, null, "SELECT econ.redefinir_senha(@id, @s, @v)",
            ct, ("s", HashSenha.GerarParaBanco(senhaProvisoria)), ("id", id), ("v", versao));
        return nova ?? throw new ConflitoEdicaoException("usuarios", id);
    }

    /// <summary>
    /// A própria pessoa cria a senha dela (1º acesso, senha provisória ou vencida). V022: o banco exige a prova da senha
    /// atual (feita com a chave do login que acabou de acontecer), exceto logo depois de entrar com senha provisória.
    /// </summary>
    public static Task TrocarPropriaSenhaAsync(BancoEconcenter banco, string novaSenha, string? senhaAtual = null,
                                               CancellationToken ct = default) =>
        banco.TrocarMinhaSenhaAsync(novaSenha, senhaAtual, ct);

    public static async Task<int> AlternarAtivoAsync(BancoEconcenter banco, UsuarioLista u, bool ativo, long usuarioLogadoId,
                                                     CancellationToken ct = default)
    {
        if (!ativo)
        {
            var admins = await AdministradoresAtivosAsync(banco, ct);
            if (!RegrasUsuarios.PodeDesativar(u.Id, u.PerfilId, usuarioLogadoId, admins, out var motivo))
                throw new RegraNegocioException(motivo);
        }
        return await Linhas.AlternarAtivoAsync(banco, "usuarios", u.Id, u.VersaoLinha, ativo, ct);
    }

    private const string LoginEmUso = "Já existe um usuário com esse login (mesmo desativado). Escolha outro.";

    private static void Validar(string nome, string login)
    {
        if (string.IsNullOrWhiteSpace(nome)) throw new RegraNegocioException("Preencha nome e usuário.");
        if (RegrasUsuarios.ValidarLogin(login) is { } e) throw new RegraNegocioException(e);
    }

    private static async Task GarantirLoginLivreAsync(NpgsqlConnection con, string login, long? exceto, CancellationToken ct)
    {
        var usado = await Sql.ScalarAsync<long>(con, null,
            "SELECT count(*) FROM econ.usuarios WHERE lower(login) = lower(@l) AND (@e::bigint IS NULL OR id <> @e::bigint)", ct,
            ("l", login.Trim()), ("e", exceto));
        if (usado > 0) throw new RegraNegocioException(LoginEmUso);
    }

    private static async Task GarantirPerfilAtivoAsync(NpgsqlConnection con, long perfilId, CancellationToken ct)
    {
        if (await Sql.ScalarAsync<long>(con, null, "SELECT count(*) FROM econ.perfis WHERE id = @p AND ativo", ct, ("p", perfilId)) == 0)
            throw new RegraNegocioException("Escolha um perfil ativo.");
    }
}

/// <summary>Usuários → Perfis e permissões.</summary>
public static class PerfisRepositorio
{
    public static async Task<List<Perfil>> ListarAsync(BancoEconcenter banco, bool incluirDesativados, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT p.id, p.codigo, p.nome, p.descricao, p.fixo, p.ativo, p.versao_linha,
                   (SELECT count(*) FROM econ.usuarios u WHERE u.perfil_id = p.id AND u.ativo)::int
              FROM econ.perfis p WHERE @todos OR p.ativo ORDER BY p.ativo DESC, p.id
            """, ("todos", incluirDesativados));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<Perfil>();
        while (await r.ReadAsync(ct))
            l.Add(new(r.GetInt64(0), r.GetString(1), r.GetString(2), r.Texto(3), r.GetBoolean(4), r.GetBoolean(5), r.GetInt32(6), r.GetInt32(7)));
        return l;
    }

    public static async Task<List<PermissaoInfo>> CatalogoAsync(BancoEconcenter banco, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, "SELECT chave, grupo, descricao, ordem FROM econ.permissoes WHERE ativo ORDER BY ordem");
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<PermissaoInfo>();
        while (await r.ReadAsync(ct)) l.Add(new(r.GetString(0), r.GetString(1), r.GetString(2), r.GetInt32(3)));
        return l;
    }

    public static async Task<HashSet<string>> PermissoesAsync(BancoEconcenter banco, long perfilId, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con,
            "SELECT permissao_chave FROM econ.perfil_permissoes WHERE perfil_id = @p AND permitido", ("p", perfilId));
        await using var r = await c.ExecuteReaderAsync(ct);
        var s = new HashSet<string>();
        while (await r.ReadAsync(ct)) s.Add(r.GetString(0));
        return s;
    }

    /// <summary>Grava as caixas marcadas. A versão do perfil serve de trava entre computadores. Retorna a nova versão.</summary>
    public static async Task<int> SalvarPermissoesAsync(BancoEconcenter banco, Perfil perfil, IEnumerable<string> marcadas,
                                                        CancellationToken ct = default)
    {
        if (perfil.Fixo) throw new RegraNegocioException("O Administrador sempre pode tudo; as permissões dele não mudam.");
        var permitidas = RegrasUsuarios.Sanear(marcadas, perfilFixo: false);

        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        var nova = await Sql.ScalarAsync<int?>(con, tx,
            "UPDATE econ.perfis SET atualizado_em = now() WHERE id = @id AND versao_linha = @v AND NOT fixo RETURNING versao_linha", ct,
            ("id", perfil.Id), ("v", perfil.VersaoLinha)) ?? throw new ConflitoEdicaoException("perfis", perfil.Id);

        var existentes = new HashSet<string>();
        await using (var c = Sql.Cmd(con, tx, "SELECT permissao_chave FROM econ.perfil_permissoes WHERE perfil_id = @p", ("p", perfil.Id)))
        await using (var r = await c.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) existentes.Add(r.GetString(0));

        foreach (var chave in Permissoes.Todas)
        {
            var pode = permitidas.Contains(chave);
            if (existentes.Contains(chave))
                await Sql.ExecAsync(con, tx, """
                    UPDATE econ.perfil_permissoes SET permitido = @ok, atualizado_em = now()
                     WHERE perfil_id = @p AND permissao_chave = @k AND permitido IS DISTINCT FROM @ok
                    """, ct, ("ok", pode), ("p", perfil.Id), ("k", chave));
            else
                await Sql.ExecAsync(con, tx,
                    "INSERT INTO econ.perfil_permissoes (perfil_id, permissao_chave, permitido) VALUES (@p, @k, @ok)", ct,
                    ("p", perfil.Id), ("k", chave), ("ok", pode));
        }
        await tx.CommitAsync(ct);
        return nova;
    }

    /// <summary>Perfil novo começa sem nenhuma permissão. Retorna o id.</summary>
    public static async Task<long> InserirAsync(BancoEconcenter banco, string nome, string? descricao, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(nome)) throw new RegraNegocioException("Dê um nome ao perfil.");
        await using var con = await banco.AbrirAsync(ct);
        await GarantirNomeLivreAsync(con, nome, null, ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        var id = (await Sql.ScalarAsync<long?>(con, tx,
            "INSERT INTO econ.perfis (nome, descricao) VALUES (@n, @d) RETURNING id", ct,
            ("n", nome.Trim()), ("d", Sql.Nulo(descricao))))!.Value;
        foreach (var chave in Permissoes.Todas)
            await Sql.ExecAsync(con, tx,
                "INSERT INTO econ.perfil_permissoes (perfil_id, permissao_chave, permitido) VALUES (@p, @k, false)", ct,
                ("p", id), ("k", chave));
        await tx.CommitAsync(ct);
        return id;
    }

    public static async Task<int> AtualizarAsync(BancoEconcenter banco, Perfil perfil, string nome, string? descricao,
                                                 CancellationToken ct = default)
    {
        if (perfil.Fixo) throw new RegraNegocioException("O perfil Administrador é fixo.");
        if (string.IsNullOrWhiteSpace(nome)) throw new RegraNegocioException("Dê um nome ao perfil.");
        await using var con = await banco.AbrirAsync(ct);
        await GarantirNomeLivreAsync(con, nome, perfil.Id, ct);
        var nova = await Sql.ScalarAsync<int?>(con, null,
            "UPDATE econ.perfis SET nome = @n, descricao = @d WHERE id = @id AND versao_linha = @v AND NOT fixo RETURNING versao_linha", ct,
            ("n", nome.Trim()), ("d", Sql.Nulo(descricao)), ("id", perfil.Id), ("v", perfil.VersaoLinha));
        return nova ?? throw new ConflitoEdicaoException("perfis", perfil.Id);
    }

    public static async Task<int> AlternarAtivoAsync(BancoEconcenter banco, Perfil perfil, bool ativo, CancellationToken ct = default)
    {
        if (perfil.Fixo) throw new RegraNegocioException("O perfil Administrador é fixo e não pode ser desativado.");
        if (!ativo && perfil.UsuariosAtivos > 0)
            throw new RegraNegocioException($"Este perfil tem {perfil.UsuariosAtivos} usuário(s) ativo(s). Mude o perfil deles antes de desativar.");
        if (ativo)
        {
            await using var con = await banco.AbrirAsync(ct);
            await GarantirNomeLivreAsync(con, perfil.Nome, perfil.Id, ct);
        }
        return await Linhas.AlternarAtivoAsync(banco, "perfis", perfil.Id, perfil.VersaoLinha, ativo, ct);
    }

    private static async Task GarantirNomeLivreAsync(NpgsqlConnection con, string nome, long? exceto, CancellationToken ct)
    {
        if (await Sql.ScalarAsync<long>(con, null,
                "SELECT count(*) FROM econ.perfis WHERE ativo AND lower(nome) = lower(@n) AND (@e::bigint IS NULL OR id <> @e::bigint)", ct,
                ("n", nome.Trim()), ("e", exceto)) > 0)
            throw new RegraNegocioException("Já existe um perfil ativo com esse nome.");
    }
}

/// <summary>Computadores conectados agora e sinal de vida das sessões.</summary>
public static class EstacoesRepositorio
{
    /// <summary>Sem sinal há mais que isso, a sessão não conta como conectada (app travou ou o PC desligou).</summary>
    public static readonly TimeSpan LimiteSinal = TimeSpan.FromMinutes(3);

    public static async Task<List<EstacaoConectada>> ConectadasAsync(BancoEconcenter banco, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT e.nome_pc, u.nome, p.nome, s.iniciada_em, s.id
              FROM econ.sessoes s
              JOIN econ.estacoes e ON e.id = s.estacao_id
              JOIN econ.usuarios u ON u.id = s.usuario_id
              JOIN econ.perfis p   ON p.id = u.perfil_id
             WHERE s.encerrada_em IS NULL AND s.ultimo_sinal_em > now() - make_interval(secs => @lim)
             ORDER BY e.nome_pc, s.iniciada_em
            """, ("lim", LimiteSinal.TotalSeconds));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<EstacaoConectada>();
        while (await r.ReadAsync(ct)) l.Add(new(r.GetString(0), r.GetString(1), r.GetString(2), r.GetDateTime(3), r.GetInt64(4)));
        return l;
    }

    public static async Task SinalAsync(BancoEconcenter banco, long sessaoId, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        // V018: renova só a sessão ligada a esta conexão (o app não altera mais a tabela de sessões); sessaoId fica para conferência
        _ = sessaoId;
        await Sql.ExecAsync(con, null, "SELECT econ.sinal()", ct);
    }

    /// <summary>
    /// Instalador do Cliente: registra este computador (atualiza se o nome já existe; insere só se não existe).
    /// Retorna o código EST-.
    /// </summary>
    public static async Task<string> RegistrarAsync(BancoEconcenter banco, string nomePc, string? local, string? versaoApp, CancellationToken ct = default)
    {
        var nome = nomePc.Trim().ToUpperInvariant();
        if (!System.Text.RegularExpressions.Regex.IsMatch(nome, "^[A-Z0-9][A-Z0-9_-]{0,30}$"))
            throw new RegraNegocioException("Nome do computador: letras, números e hífen (ex.: RECEPCAO-01).");
        await using var con = await banco.AbrirAsync(ct);
        var codigo = await Sql.ScalarAsync<string>(con, null, """
            UPDATE econ.estacoes SET local = @l, versao_app = @v, ativo = true WHERE upper(nome_pc) = @n RETURNING codigo
            """, ct, ("l", Sql.Nulo(local)), ("v", versaoApp), ("n", nome));
        return codigo ?? (await Sql.ScalarAsync<string>(con, null,
            "INSERT INTO econ.estacoes (nome_pc, local, versao_app) VALUES (@n, @l, @v) RETURNING codigo", ct,
            ("n", nome), ("l", Sql.Nulo(local)), ("v", versaoApp)))!;
    }

    /// <summary>Outros computadores onde o mesmo usuário está conectado agora (aviso de sessão dupla).</summary>
    public static async Task<List<string>> OutrasEstacoesDoUsuarioAsync(NpgsqlConnection con, long usuarioId, long sessaoAtual,
                                                                        CancellationToken ct = default)
    {
        await using var c = Sql.Cmd(con, """
            SELECT DISTINCT e.nome_pc FROM econ.sessoes s JOIN econ.estacoes e ON e.id = s.estacao_id
             WHERE s.usuario_id = @u AND s.id <> @s AND s.encerrada_em IS NULL
               AND s.ultimo_sinal_em > now() - make_interval(secs => @lim)
               AND upper(e.nome_pc) <> upper(current_setting('econ.estacao', true))
            """, ("u", usuarioId), ("s", sessaoAtual), ("lim", LimiteSinal.TotalSeconds));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<string>();
        while (await r.ReadAsync(ct)) l.Add(r.GetString(0));
        return l;
    }
}
