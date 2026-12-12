using Econcenter.Core.Dominio;
using Econcenter.Dados.Repositorios;

namespace Econcenter.Dados.Celular;

/// <summary>Um celular autorizado, como a tela mostra (nunca o token nem a chave).</summary>
public sealed record CelularAutorizado(long Id, string Codigo, long UsuarioId, string UsuarioNome, string Nome, DateTime? UltimoAcesso,
                                       bool Ativo, DateTime CriadoEm, int VersaoLinha);

/// <summary>O que a ponte do celular precisa para atender um aparelho: o canal na nuvem (hash do token) e a chave da cifra.</summary>
public sealed record CelularAtivo(long Id, string Codigo, long UsuarioId, string Canal, byte[] Chave);

/// <summary>Pessoa que pode usar a Marina (e portanto ter celular autorizado).</summary>
public sealed record PessoaMarina(long Id, string Nome);

/// <summary>
/// econ.celulares (Parte 10): autorizar por QR code, listar e desativar. O token e a chave só existem no QR code e no celular;
/// o banco guarda só o hash do token. A chave de cada celular é HMAC-SHA256(chave da clínica, hash do token): a chave da
/// clínica fica nos segredos cifrados da integração "nuvem" (CofreSegredos) e nunca sai do PC — a nuvem conhece o hash, mas
/// não consegue montar a chave. Nada se apaga: desativar corta o acesso.
/// </summary>
public static class CelularesRepositorio
{
    /// <summary>
    /// Autoriza um celular novo. Devolve o endereço que vai no QR code: <c>{nuvem}/c#{token}.{chave}</c>.
    /// O que vem depois do "#" nunca é enviado a servidor nenhum (fica no celular).
    /// </summary>
    public static async Task<(CelularAutorizado Celular, string Endereco)> AutorizarAsync(BancoEconcenter banco, long usuarioId, string nome,
                                                                                         string baseNuvem, CancellationToken ct = default)
    {
        nome = (nome ?? "").Trim();
        if (nome.Length is 0 or > 60) throw new RegraNegocioException("Dê um nome ao celular (até 60 letras), por exemplo “Celular da Dra.”.");
        if (!Uri.TryCreate(baseNuvem, UriKind.Absolute, out var u) || u.Scheme != "https")
            throw new RegraNegocioException("Configure o endereço do serviço na nuvem (https://…) em Integrações.");
        var token = CifraCelular.NovoToken();
        var canal = CifraCelular.Canal(token);
        var chave = ChaveDo(await ChaveDaClinicaAsync(banco, criar: true, ct), canal);
        await using var con = await banco.AbrirAsync(ct);
        var id = (await Sql.ScalarAsync<long?>(con, null, """
            INSERT INTO econ.celulares (usuario_id, nome, token_hash) VALUES (@u, @n, @h) RETURNING id
            """, ct, ("u", usuarioId), ("n", nome), ("h", canal)))!.Value;
        var cel = (await ListarAsync(banco, ct)).Single(c => c.Id == id);
        return (cel, $"{baseNuvem.Trim().TrimEnd('/')}/c#{token}.{CifraCelular.B64(chave)}");
    }

    /// <summary>Todos os celulares (ativos primeiro).</summary>
    public static async Task<List<CelularAutorizado>> ListarAsync(BancoEconcenter banco, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT c.id, c.codigo, c.usuario_id, u.nome, c.nome, c.ultimo_acesso, c.ativo, c.criado_em, c.versao_linha
              FROM econ.celulares c JOIN econ.usuarios u ON u.id = c.usuario_id
             ORDER BY c.ativo DESC, c.id DESC
            """);
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<CelularAutorizado>();
        while (await r.ReadAsync(ct))
            l.Add(new(r.GetInt64(0), r.GetString(1), r.GetInt64(2), r.GetString(3), r.GetString(4), r.DataHora(5)?.ToLocalTime(), r.GetBoolean(6),
                      r.GetDateTime(7).ToLocalTime(), r.GetInt32(8)));
        return l;
    }

    /// <summary>Desativa (o celular perde o acesso na próxima volta da ponte). Versão velha → conflito.</summary>
    public static async Task DesativarAsync(BancoEconcenter banco, long id, int versaoVista, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        _ = await Sql.ScalarAsync<int?>(con, null, "UPDATE econ.celulares SET ativo = false WHERE id = @id AND versao_linha = @v RETURNING versao_linha",
                                        ct, ("id", id), ("v", versaoVista)) ?? throw new ConflitoEdicaoException("celulares", id);
    }

    /// <summary>Celulares ativos com a chave (só para a ponte; nunca para a tela). Sem a chave da clínica → nenhum.</summary>
    public static async Task<List<CelularAtivo>> AtivosAsync(BancoEconcenter banco, CancellationToken ct = default)
    {
        byte[] daClinica;
        try { daClinica = await ChaveDaClinicaAsync(banco, criar: false, ct); }
        catch (RegraNegocioException) { return []; }   // nenhum celular autorizado ainda (ou a senha do banco mudou: autorize de novo)
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, "SELECT id, codigo, usuario_id, token_hash FROM econ.celulares WHERE ativo ORDER BY id");
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<CelularAtivo>();
        while (await r.ReadAsync(ct))
            l.Add(new(r.GetInt64(0), r.GetString(1), r.GetInt64(2), r.GetString(3), ChaveDo(daClinica, r.GetString(3))));
        return l;
    }

    private const string SegredoChave = "chave_celulares";

    /// <summary>A chave do celular: HMAC-SHA256(chave da clínica, hash do token).</summary>
    public static byte[] ChaveDo(byte[] daClinica, string canal) =>
        System.Security.Cryptography.HMACSHA256.HashData(daClinica, System.Text.Encoding.UTF8.GetBytes(canal));

    /// <summary>A chave da clínica (segredo da integração "nuvem"); criada no primeiro celular autorizado.</summary>
    private static async Task<byte[]> ChaveDaClinicaAsync(BancoEconcenter banco, bool criar, CancellationToken ct)
    {
        Integracao linha;
        try { linha = await IntegracoesRepositorio.LerAsync(banco, "nuvem", ct); }
        catch (Exception ex) when (ex is System.Security.Cryptography.CryptographicException or System.Text.Json.JsonException)
        { throw new RegraNegocioException("Não consegui abrir os segredos da integração com a nuvem."); }
        if (linha.Segredo(SegredoChave) is { } guardada) return CifraCelular.DeB64(guardada);
        if (!criar) throw new RegraNegocioException("Nenhum celular autorizado.");
        var nova = CifraCelular.NovaChave();
        await IntegracoesRepositorio.SalvarAsync(banco, linha, linha.Id is null ? "econcenter" : linha.Provedor, linha.Config,
                                                 new Dictionary<string, string?> { [SegredoChave] = CifraCelular.B64(nova) }, linha.Habilitada, ct);
        return nova;
    }

    /// <summary>Último acesso (a ponte chama no máximo uma vez por minuto por celular).</summary>
    public static async Task RegistrarAcessoAsync(BancoEconcenter banco, long id, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await Sql.ExecAsync(con, null, "UPDATE econ.celulares SET ultimo_acesso = now() WHERE id = @id AND ativo", ct, ("id", id));
    }

    /// <summary>Quem pode ter celular autorizado: usuários ativos com a permissão de usar a Marina.</summary>
    public static async Task<List<PessoaMarina>> PessoasAsync(BancoEconcenter banco, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT u.id, u.nome FROM econ.usuarios u
             WHERE u.ativo AND (u.perfil_id = 0   -- Administrador: tudo
                   OR EXISTS (SELECT 1 FROM econ.perfil_permissoes pp WHERE pp.perfil_id = u.perfil_id AND pp.permissao_chave = 'marina_usar' AND pp.permitido))
             ORDER BY u.nome
            """);
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<PessoaMarina>();
        while (await r.ReadAsync(ct)) l.Add(new(r.GetInt64(0), r.GetString(1)));
        return l;
    }
}
