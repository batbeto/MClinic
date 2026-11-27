using Econcenter.Core.Dominio;
using Npgsql;

namespace Econcenter.Dados.Repositorios;

public sealed record LogoClinica(byte[] Bytes, string Tipo)
{
    public const int TamanhoMaximo = 1024 * 1024;   // 1 MB
    public string DataUrl => $"data:{Tipo};base64,{Convert.ToBase64String(Bytes)}";
}

/// <summary>Configurações → Clínica e profissional + Aparência (linha única econ.clinica).</summary>
public static class ClinicaRepositorio
{
    private const string Colunas = """
        nome, slogan, razao_social, cnpj, inscricao_municipal, telefone, whatsapp, email, site,
        cep, logradouro, numero, complemento, bairro, cidade, uf,
        profissional_nome, profissional_crm, profissional_uf, profissional_especialidade, profissional_rqe, profissional_email,
        cor_menu, cor_no_laudo, versao_linha, logo, logo_tipo
        """;

    public static async Task<(DadosClinica Dados, LogoClinica? Logo)> ObterAsync(BancoEconcenter banco, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, $"SELECT {Colunas} FROM econ.clinica WHERE id = 0");
        await using var r = await c.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return (new DadosClinica(), null);
        var d = new DadosClinica
        {
            Nome = r.GetString(0), Slogan = r.Texto(1), RazaoSocial = r.Texto(2), Cnpj = r.Texto(3), InscricaoMunicipal = r.Texto(4),
            Telefone = r.Texto(5), Whatsapp = r.Texto(6), Email = r.Texto(7), Site = r.Texto(8),
            Cep = r.Texto(9), Logradouro = r.Texto(10), Numero = r.Texto(11), Complemento = r.Texto(12), Bairro = r.Texto(13),
            Cidade = r.Texto(14), Uf = r.Texto(15)?.Trim(),
            ProfissionalNome = r.Texto(16), ProfissionalCrm = r.Texto(17), ProfissionalUf = r.Texto(18)?.Trim(),
            ProfissionalEspecialidade = r.Texto(19), ProfissionalRqe = r.Texto(20), ProfissionalEmail = r.Texto(21),
            CorMenu = r.GetString(22), CorNoLaudo = r.GetBoolean(23), VersaoLinha = r.GetInt32(24),
        };
        LogoClinica? logo = r.IsDBNull(25) || r.IsDBNull(26) ? null : new((byte[])r[25], r.GetString(26));
        return (d, logo);
    }

    /// <summary>Grava os dados (e a logo, se <paramref name="trocarLogo"/>). Retorna a nova versão.</summary>
    public static async Task<int> SalvarAsync(BancoEconcenter banco, DadosClinica d, bool trocarLogo, LogoClinica? logo,
                                              CancellationToken ct = default)
    {
        if (d.Validar() is { } erro) throw new RegraNegocioException(erro);
        if (logo is not null && (logo.Bytes.Length > LogoClinica.TamanhoMaximo || logo.Tipo is not ("image/png" or "image/jpeg")))
            throw new RegraNegocioException("A logo precisa ser PNG ou JPG de até 1 MB.");

        await using var con = await banco.AbrirAsync(ct);
        var nova = await Sql.ScalarAsync<int?>(con, null, $"""
            UPDATE econ.clinica SET
                nome = @nome, slogan = @slogan, razao_social = @razao, cnpj = @cnpj, inscricao_municipal = @im,
                telefone = @tel, whatsapp = @zap, email = @email, site = @site,
                cep = @cep, logradouro = @rua, numero = @num, complemento = @comp, bairro = @bairro, cidade = @cidade, uf = @uf,
                profissional_nome = @pnome, profissional_crm = @crm, profissional_uf = @puf,
                profissional_especialidade = @esp, profissional_rqe = @rqe, profissional_email = @pemail,
                profissional_registro = @registro,
                cor_menu = @cor, cor_no_laudo = @corlaudo, cor_laudo = @corlaudohex
                {(trocarLogo ? ", logo = @logo, logo_tipo = @logotipo" : "")}
             WHERE id = 0 AND versao_linha = @v
            RETURNING versao_linha
            """, ct,
            ("nome", d.Nome.Trim()), ("slogan", Sql.Nulo(d.Slogan)), ("razao", Sql.Nulo(d.RazaoSocial)), ("cnpj", Sql.Nulo(d.Cnpj)),
            ("im", Sql.Nulo(d.InscricaoMunicipal)), ("tel", Sql.Nulo(d.Telefone)), ("zap", Sql.Nulo(d.Whatsapp)),
            ("email", Sql.Nulo(d.Email)), ("site", Sql.Nulo(d.Site)), ("cep", Sql.Nulo(d.Cep)), ("rua", Sql.Nulo(d.Logradouro)),
            ("num", Sql.Nulo(d.Numero)), ("comp", Sql.Nulo(d.Complemento)), ("bairro", Sql.Nulo(d.Bairro)),
            ("cidade", Sql.Nulo(d.Cidade)), ("uf", Sql.Nulo(d.Uf?.ToUpperInvariant())),
            ("pnome", Sql.Nulo(d.ProfissionalNome)), ("crm", Sql.Nulo(d.ProfissionalCrm)), ("puf", Sql.Nulo(d.ProfissionalUf?.ToUpperInvariant())),
            ("esp", Sql.Nulo(d.ProfissionalEspecialidade)), ("rqe", Sql.Nulo(d.ProfissionalRqe)), ("pemail", Sql.Nulo(d.ProfissionalEmail)),
            ("registro", Sql.Nulo(d.Registro)), ("cor", d.CorMenu.ToUpperInvariant()), ("corlaudo", d.CorNoLaudo),
            ("corlaudohex", d.CorLaudo.ToUpperInvariant()),
            ("logo", logo?.Bytes), ("logotipo", logo?.Tipo), ("v", d.VersaoLinha));
        return nova ?? throw new ConflitoEdicaoException("clinica", 0);
    }

    /// <summary>Imagem de fundo da tela de login (até 3 MB). Lida antes do login, separada dos outros dados.</summary>
    public const int FundoTamanhoMaximo = 3 * 1024 * 1024;

    public static async Task<LogoClinica?> FundoLoginAsync(BancoEconcenter banco, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, "SELECT fundo_login, fundo_login_tipo FROM econ.clinica WHERE id = 0");
        await using var r = await c.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) && !r.IsDBNull(0) && !r.IsDBNull(1) ? new LogoClinica((byte[])r[0], r.GetString(1)) : null;
    }

    /// <summary>Troca (ou tira, com null) a imagem de fundo do login. Trava otimista na linha da clínica; retorna a nova versão.</summary>
    public static async Task<int> SalvarFundoLoginAsync(BancoEconcenter banco, int versao, LogoClinica? imagem, CancellationToken ct = default)
    {
        if (imagem is not null && (imagem.Bytes.Length > FundoTamanhoMaximo || imagem.Tipo is not ("image/png" or "image/jpeg")))
            throw new RegraNegocioException("Use uma imagem PNG ou JPG de até 3 MB.");
        await using var con = await banco.AbrirAsync(ct);
        return await Sql.ScalarAsync<int?>(con, null, """
            UPDATE econ.clinica SET fundo_login = @i, fundo_login_tipo = @t WHERE id = 0 AND versao_linha = @v RETURNING versao_linha
            """, ct, ("i", imagem?.Bytes), ("t", imagem?.Tipo), ("v", versao)) ?? throw new ConflitoEdicaoException("clinica", 0);
    }
}

/// <summary>Ajustes chave/valor (econ.configuracoes).</summary>
public static class ConfiguracoesRepositorio
{

    public static async Task<Dictionary<string, string?>> ObterAsync(BancoEconcenter banco, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        return await ObterAsync(con, ct);
    }

    public static async Task<Dictionary<string, string?>> ObterAsync(NpgsqlConnection con, CancellationToken ct = default)
    {
        var d = new Dictionary<string, string?>();
        await using var c = Sql.Cmd(con, "SELECT chave, valor FROM econ.configuracoes");
        await using var r = await c.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) d[r.GetString(0)] = r.Texto(1);
        return d;
    }

    /// <summary>UPDATE primeiro; INSERT só se a chave não existir (sem ON CONFLICT, para não pular números).</summary>
    public static async Task SalvarAsync(BancoEconcenter banco, IReadOnlyDictionary<string, string> valores, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        foreach (var (chave, valor) in valores)
        {
            var n = await Sql.ExecAsync(con, tx,
                "UPDATE econ.configuracoes SET valor = @v, atualizado_em = now() WHERE chave = @k AND valor IS DISTINCT FROM @v", ct,
                ("k", chave), ("v", valor));
            if (n == 0)
                await Sql.ExecAsync(con, tx,
                    "INSERT INTO econ.configuracoes (chave, valor) SELECT @k, @v WHERE NOT EXISTS (SELECT 1 FROM econ.configuracoes WHERE chave = @k)",
                    ct, ("k", chave), ("v", valor));
        }
        await tx.CommitAsync(ct);
    }
}
