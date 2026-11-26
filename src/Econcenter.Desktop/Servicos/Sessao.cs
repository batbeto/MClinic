using Econcenter.Core;
using Econcenter.Core.Configuracao;
using Econcenter.Core.Dominio;
using Econcenter.Core.Seguranca;
using Econcenter.Dados;
using Npgsql;

namespace Econcenter.Desktop.Servicos;

/// <summary>Conexão + usuário logado nesta estação.</summary>
public sealed class Sessao(ICifradorLocal cifrador)
{
    public string CaminhoConfig { get; set; } = ConfigIni.CaminhoPadrao;
    public ConfigIni? Config { get; private set; }
    public BancoEconcenter? Banco { get; private set; }
    public UsuarioLogado? Usuario { get; private set; }
    private long? _sessaoId;

    public event Action? AoMudar;

    public enum ResultadoLogin { Ok, Invalido, Bloqueado, SemConexao }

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

    public async Task<ResultadoLogin> EntrarAsync(string login, string senha)
    {
        try
        {
            if (Banco is null) Preparar();
            await using var con = await Banco!.AbrirAsync();

            long id; string codigo, nome, perfilNome, hash; long perfilId; int falhas; DateTime? bloqueadoAte; bool ativo;
            await using (var q = new NpgsqlCommand("""
                SELECT u.id, u.codigo, u.nome, u.perfil_id, p.nome, coalesce(u.senha_hash, ''),
                       u.tentativas_falhas, u.bloqueado_ate, u.ativo
                  FROM econ.usuarios u JOIN econ.perfis p ON p.id = u.perfil_id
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
                (id, codigo, nome, perfilId, perfilNome, hash, falhas, bloqueadoAte, ativo) =
                    (r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetInt64(3), r.GetString(4), r.GetString(5),
                     r.GetInt32(6), r.IsDBNull(7) ? (DateTime?)null : r.GetDateTime(7), r.GetBoolean(8));
            }

            if (!ativo) { await RegistrarTentativaAsync(con, login, false, "inativo"); return ResultadoLogin.Invalido; }
            if (bloqueadoAte > DateTime.UtcNow) { await RegistrarTentativaAsync(con, login, false, "bloqueado"); return ResultadoLogin.Bloqueado; }

            if (!HashSenha.Conferir(senha, hash))
            {
                // 5 erros seguidos = bloqueio de 15 minutos (configurável em econ.configuracoes)
                await using var up = new NpgsqlCommand("""
                    UPDATE econ.usuarios SET tentativas_falhas = tentativas_falhas + 1,
                           bloqueado_ate = CASE WHEN tentativas_falhas + 1 >= 5 THEN now() + interval '15 minutes' END
                     WHERE id = @id
                    """, con);
                up.Parameters.AddWithValue("id", id);
                await up.ExecuteNonQueryAsync();
                await RegistrarTentativaAsync(con, login, false, "senha_incorreta");
                return falhas + 1 >= 5 ? ResultadoLogin.Bloqueado : ResultadoLogin.Invalido;
            }

            // Sucesso
            Banco.DefinirUsuario(id);
            await using var con2 = await Banco.AbrirAsync();   // conexão já com o usuário definido
            var perms = new HashSet<string>();
            await using (var p = new NpgsqlCommand(
                "SELECT permissao_chave FROM econ.perfil_permissoes WHERE perfil_id = @p AND permitido", con2))
            {
                p.Parameters.AddWithValue("p", perfilId);
                await using var r = await p.ExecuteReaderAsync();
                while (await r.ReadAsync()) perms.Add(r.GetString(0));
            }
            await using (var s = new NpgsqlCommand("""
                WITH upd AS (
                    UPDATE econ.estacoes SET ultimo_acesso_em = now() WHERE upper(nome_pc) = upper(@e) RETURNING id),
                ins AS (   -- sem ON CONFLICT para não "pular" números da sequence
                    INSERT INTO econ.estacoes (nome_pc, ultimo_acesso_em)
                    SELECT @e, now() WHERE NOT EXISTS (SELECT 1 FROM upd) RETURNING id),
                est AS (SELECT id FROM upd UNION ALL SELECT id FROM ins),
                u AS (UPDATE econ.usuarios SET tentativas_falhas = 0, bloqueado_ate = NULL, ultimo_acesso_em = now()
                       WHERE id = @u)
                INSERT INTO econ.sessoes (usuario_id, estacao_id) SELECT @u, id FROM est RETURNING id
                """, con2))
            {
                s.Parameters.AddWithValue("e", Banco.Estacao);
                s.Parameters.AddWithValue("u", id);
                _sessaoId = (long)(await s.ExecuteScalarAsync())!;
            }
            await RegistrarTentativaAsync(con2, login, true, null);

            Usuario = new UsuarioLogado(id, codigo, nome, perfilId, perfilNome, perms, Banco.Estacao);
            AoMudar?.Invoke();
            return ResultadoLogin.Ok;
        }
        catch (Exception ex) when (ex is NpgsqlException or ConfigIniException or TimeoutException or System.Net.Sockets.SocketException)
        {
            return ResultadoLogin.SemConexao;
        }
    }

    public Task<ResultadoTeste> TestarConexaoAsync() => TesteConexaoBanco.ExecutarAsync(CaminhoConfig, cifrador);

    public async Task EncerrarAsync()
    {
        if (Banco is null || _sessaoId is null) return;
        await using var con = await Banco.AbrirAsync();
        await using var c = new NpgsqlCommand("UPDATE econ.sessoes SET encerrada_em = now() WHERE id = @id", con);
        c.Parameters.AddWithValue("id", _sessaoId.Value);
        await c.ExecuteNonQueryAsync();
    }

    private static async Task RegistrarTentativaAsync(NpgsqlConnection con, string login, bool ok, string? motivo)
    {
        await using var c = new NpgsqlCommand(
            "INSERT INTO econ.tentativas_login (login, estacao, sucesso, motivo) VALUES (@l, current_setting('econ.estacao', true), @s, @m)", con);
        c.Parameters.AddWithValue("l", login);
        c.Parameters.AddWithValue("s", ok);
        c.Parameters.AddWithValue("m", (object?)motivo ?? DBNull.Value);
        await c.ExecuteNonQueryAsync();
    }
}
