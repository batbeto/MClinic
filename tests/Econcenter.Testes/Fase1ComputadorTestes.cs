using System.Security.Cryptography;
using Econcenter.Core.Configuracao;
using Econcenter.Core.Dominio;
using Econcenter.Core.Seguranca;
using Econcenter.Dados;
using Econcenter.Dados.Seguranca;
using Npgsql;

namespace Econcenter.Testes;

/// <summary>
/// V020 — sexta auditoria hostil: o IP não identifica o computador. Cada ataque abaixo roda contra o banco real, com o
/// usuário do app (econcenter_app): código roubado em outro PC atrás do MESMO endereço (NAT/VPN/proxy/socket), resposta de
/// login capturada, chave PBKDF2 capturada, prova do computador capturada, computador revogado, conexões do pool trocando
/// de pessoa em paralelo e erros de senha escondidos com ROLLBACK.
/// </summary>
public class Fase1ComputadorTestes
{
    private static BancoEconcenter B => BancoTeste.Banco;
    private static string Senha => Fase1AutorizacaoBancoTestes.SenhaDeTeste;

    internal static NpgsqlConnection Crua(string? host = null)
    {
        var b = new NpgsqlConnectionStringBuilder(BancoTeste.StringConexao) { Pooling = false };
        if (host is not null)
        {
            b.Host = host;
            if (host.StartsWith('/')) b.SslMode = SslMode.Disable;   // socket local (no próprio servidor) não tem TLS
        }
        return new(b.ConnectionString);
    }

    internal static async Task<object?> Em(NpgsqlConnection con, string sql, params (string, object?)[] p)
    {
        await using var cmd = new NpgsqlCommand(sql, con);
        foreach (var (n, v) in p) cmd.Parameters.AddWithValue(n, v ?? DBNull.Value);
        return await cmd.ExecuteScalarAsync();
    }

    internal static async Task<object?> Em(BancoEconcenter b, string sql, params (string, object?)[] p)
    {
        await using var con = await b.AbrirAsync();
        return await Em(con, sql, p);
    }

    /// <summary>Resposta correta da senha para o desafio que esta conexão acabou de receber.</summary>
    internal static async Task<byte[]> ProvaDaSenhaAsync(NpgsqlConnection con, string login, string senha)
    {
        await using var q = new NpgsqlCommand("SELECT p.iteracoes, p.salt, econ.desafio() FROM econ.login_parametros(@l) p", con);
        q.Parameters.AddWithValue("l", login);
        await using var r = await q.ExecuteReaderAsync();
        await r.ReadAsync();
        var chave = HashSenha.DerivarChaveBytes(senha, r.GetInt32(0), r.GetString(1));
        return ProvaDesafio.Calcular(chave, ProvaDesafio.Login, r.GetFieldValue<byte[]>(2));
    }

    internal static async Task<string> EntrarComProvaAsync(NpgsqlConnection con, string login, byte[] prova) =>
        (string)(await Em(con, "SELECT resultado FROM econ.entrar(@l, @p, 'PC-CRU', NULL, NULL, NULL, @vn)",
            ("l", login), ("p", prova), ("vn", ProvaDesafio.Verificador(ProvaDesafio.NovoSegredo()))))!;

    /// <summary>Login "na mão" com uma resposta qualquer, num desafio novo (usado também pelos testes da V017).</summary>
    internal static async Task<string> EntrarCruAsync(string login, byte[] prova)
    {
        await using var con = Crua();
        await con.OpenAsync();
        await Em(con, "SELECT econ.desafio()");
        return await EntrarComProvaAsync(con, login, prova);
    }

    internal static async Task<(long? Usuario, byte[]? Desafio)> UsarSessaoAsync(NpgsqlConnection con, string codigo)
    {
        await using var c = new NpgsqlCommand("SELECT usuario_id, desafio FROM econ.usar_sessao(@t)", con);
        c.Parameters.AddWithValue("t", codigo);
        await using var r = await c.ExecuteReaderAsync();
        await r.ReadAsync();
        return (r.IsDBNull(0) ? null : r.GetInt64(0), r.IsDBNull(1) ? null : r.GetFieldValue<byte[]>(1));
    }

    internal static Task<object?> ProvarAsync(NpgsqlConnection con, string codigo, byte[] prova) =>
        Em(con, "SELECT econ.provar_sessao(@t, NULL, @p)", ("t", codigo), ("p", prova));

    // ------------------------------------------------------------------ primitivas

    [Fact]
    public void Prova_confere_so_com_o_segredo_e_o_desafio_certos()
    {
        var segredo = ProvaDesafio.NovoSegredo();
        var desafio = RandomNumberGenerator.GetBytes(32);
        var prova = ProvaDesafio.Calcular(segredo, ProvaDesafio.Dispositivo, desafio);
        var verificador = ProvaDesafio.Verificador(segredo);
        Assert.True(ProvaDesafio.Confere(verificador, ProvaDesafio.Dispositivo, desafio, prova));
        Assert.False(ProvaDesafio.Confere(verificador, ProvaDesafio.Login, desafio, prova));                       // outra finalidade
        Assert.False(ProvaDesafio.Confere(verificador, ProvaDesafio.Dispositivo, RandomNumberGenerator.GetBytes(32), prova));
        Assert.NotEqual(segredo, prova);                                                                         // não vaza o segredo
    }

    [Fact]
    public void Credencial_do_computador_fica_cifrada_no_arquivo_e_arquivo_ruim_vira_computador_novo()
    {
        var pasta = Directory.CreateTempSubdirectory("econ-disp-").FullName;
        var caminho = Path.Combine(pasta, "dispositivo.dat");
        var g = new GuardaDispositivoArquivo(caminho, new CifradorDeTeste());
        Assert.Null(g.Ler());
        var segredo = ProvaDesafio.NovoSegredo();
        g.Gravar(7, segredo);
        Assert.DoesNotContain(Convert.ToBase64String(segredo), File.ReadAllText(caminho));
        var lido = g.Ler()!.Value;
        Assert.Equal(7L, lido.Id);
        Assert.Equal(segredo, lido.Segredo);
        File.WriteAllText(caminho, "lixo");
        Assert.Null(g.Ler());
        g.Gravar(8, segredo);
        g.Esquecer();
        Assert.Null(g.Ler());
        Assert.Single(Directory.GetFiles(pasta, "dispositivo.dat.revogado-*"));   // nada se apaga
    }

    private sealed class CifradorDeTeste : ICifradorLocal
    {
        public string Cifrar(string t) => "c:" + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(new string(t.Reverse().ToArray())));
        public string Decifrar(string c) => new(System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(c[2..])).Reverse().ToArray());
    }

    [FatoBanco]
    public async Task Hmac_e_prova_do_banco_batem_com_o_dotnet()
    {
        await using var con = await B.AbrirAsync();
        foreach (var tam in new[] { 32, 64, 100 })
        {
            var chave = RandomNumberGenerator.GetBytes(tam);
            var msg = RandomNumberGenerator.GetBytes(45);
            Assert.Equal(HMACSHA256.HashData(chave, msg), (byte[])(await Em(con, "SELECT econ.hmac_sha256(@k, @m)", ("k", chave), ("m", msg)))!);
        }
        var segredo = ProvaDesafio.NovoSegredo();
        var desafio = RandomNumberGenerator.GetBytes(32);
        var prova = ProvaDesafio.Calcular(segredo, ProvaDesafio.Dispositivo, desafio);
        const string sql = "SELECT econ.prova_confere(@v, 'econ-disp|', @d, @p)";
        Assert.True((bool)(await Em(con, sql, ("v", ProvaDesafio.Verificador(segredo)), ("d", desafio), ("p", prova)))!);
        prova[5] ^= 1;
        Assert.False((bool)(await Em(con, sql, ("v", ProvaDesafio.Verificador(segredo)), ("d", desafio), ("p", prova)))!);
    }

    // ------------------------------------------------------------------ ataques

    [FatoBanco]
    public async Task Codigo_roubado_em_outro_pc_atras_do_mesmo_endereco_e_recusado()
    {
        var (_, vitima) = await Fase1AutorizacaoBancoTestes.UsuarioDoPerfilAsync("Recep");
        var (_, invasor) = await Fase1AutorizacaoBancoTestes.UsuarioDoPerfilAsync("Recep");
        await using var pcA = new BancoEconcenter(BancoTeste.StringConexao, "PC-A");
        var (idA, codigo) = await BancoTeste.EntrarComCodigoAsync(pcA, vitima, Senha);
        Assert.Equal(idA, (long)(await Em(pcA, "SELECT econ.usuario_atual()"))!);

        // o invasor tem um computador registrado de verdade (entrou com a própria senha) e sai pelo MESMO endereço
        await using var pcB = new BancoEconcenter(BancoTeste.StringConexao, "PC-B");
        await BancoTeste.EntrarAsync(pcB, invasor, Senha);
        Assert.Equal(await Em(pcA, "SELECT inet_client_addr()::text"), await Em(pcB, "SELECT inet_client_addr()::text"));
        pcB.DefinirSessao(codigo);
        await Assert.ThrowsAsync<RegraNegocioException>(() => pcB.AbrirAsync());

        // à mão, pelo mesmo endereço e, se houver, pelo socket local (onde o endereço é NULL dos dois lados)
        var caminhos = new List<string?> { null };
        if (Environment.GetEnvironmentVariable("ECON_TESTE_SOCKET") is { Length: > 0 } sock) caminhos.Add(sock);
        foreach (var host in caminhos)
        {
            await using var con = Crua(host);
            await con.OpenAsync();
            var (usuario, desafio) = await UsarSessaoAsync(con, codigo);
            Assert.Null(usuario);                       // só o código não liga
            Assert.Equal(32, desafio!.Length);
            Assert.IsType<DBNull>(await ProvarAsync(con, codigo, RandomNumberGenerator.GetBytes(32)));
            Assert.IsType<DBNull>(await Em(con, "SELECT econ.usuario_atual()"));
        }
        Assert.Equal(idA, (long)(await Em(pcA, "SELECT econ.usuario_atual()"))!);   // a vítima segue normal
    }

    [FatoBanco]
    public async Task Resposta_de_login_capturada_e_chave_pbkdf2_capturada_nao_entram()
    {
        var (_, login) = await Fase1AutorizacaoBancoTestes.UsuarioDoPerfilAsync("Recep");
        await using var vitima = Crua();
        await vitima.OpenAsync();
        var capturada = await ProvaDaSenhaAsync(vitima, login, Senha);

        await using var invasor = Crua();
        await invasor.OpenAsync();
        await Em(invasor, "SELECT econ.desafio()");
        Assert.Equal("invalido", await EntrarComProvaAsync(invasor, login, capturada));   // outra conexão, outro desafio

        Assert.Equal("ok", await EntrarComProvaAsync(vitima, login, capturada));          // a vítima entra (1º uso)
        Assert.Equal("invalido", await EntrarComProvaAsync(vitima, login, capturada));    // de novo: desafio já usado

        // a chave PBKDF2 em si (o que a V019 mandava) não é mais aceita: nem a função antiga existe, nem como resposta
        var ex = await Assert.ThrowsAsync<PostgresException>(() =>
            Em(invasor, "SELECT * FROM econ.entrar(@l::text, 'chave'::text, 'PC'::text, NULL::text)", ("l", login)));
        Assert.Equal("42883", ex.SqlState);
        string salt; int voltas;
        await using (var c = new NpgsqlCommand("SELECT iteracoes, salt FROM econ.login_parametros(@l)", invasor))
        {
            c.Parameters.AddWithValue("l", login);
            await using var r = await c.ExecuteReaderAsync();
            await r.ReadAsync();
            (voltas, salt) = (r.GetInt32(0), r.GetString(1));
        }
        await Em(invasor, "SELECT econ.desafio()");
        Assert.Equal("invalido", await EntrarComProvaAsync(invasor, login, HashSenha.DerivarChaveBytes(Senha, voltas, salt)));
    }

    [FatoBanco]
    public async Task Prova_do_computador_capturada_nao_serve_em_outra_conexao_nem_duas_vezes()
    {
        var (_, login) = await Fase1AutorizacaoBancoTestes.UsuarioDoPerfilAsync("Recep");
        var guarda = new GuardaDispositivoMemoria();
        await using var pc = new BancoEconcenter(BancoTeste.StringConexao, "PC-VITIMA");
        pc.UsarGuardaDispositivo(guarda);
        var (id, codigo) = await BancoTeste.EntrarComCodigoAsync(pc, login, Senha);
        var segredo = guarda.Ler()!.Value.Segredo;

        await using var vitima = Crua();
        await vitima.OpenAsync();
        var (_, desafioV) = await UsarSessaoAsync(vitima, codigo);
        var capturada = ProvaDesafio.Calcular(segredo, ProvaDesafio.Dispositivo, desafioV!);

        await using var invasor = Crua();
        await invasor.OpenAsync();
        await UsarSessaoAsync(invasor, codigo);
        Assert.IsType<DBNull>(await ProvarAsync(invasor, codigo, capturada));
        Assert.IsType<DBNull>(await Em(invasor, "SELECT econ.usuario_atual()"));

        Assert.Equal(id, (long)(await ProvarAsync(vitima, codigo, capturada))!);            // a dona da prova, uma vez
        Assert.IsType<DBNull>(await ProvarAsync(vitima, codigo, capturada));                 // a segunda já não vale
        Assert.IsType<DBNull>(await Em(vitima, "SELECT econ.usuario_atual()"));
    }

    [FatoBanco]
    public async Task Computador_revogado_perde_a_sessao_na_hora_e_volta_so_como_computador_novo()
    {
        var (_, login) = await Fase1AutorizacaoBancoTestes.UsuarioDoPerfilAsync("Recep");
        var guarda = new GuardaDispositivoMemoria();
        await using var pc = new BancoEconcenter(BancoTeste.StringConexao, "PC-REVOGAR");
        pc.UsarGuardaDispositivo(guarda);
        var id = await BancoTeste.EntrarAsync(pc, login, Senha);
        var disp = guarda.Ler()!.Value.Id;
        await using var aberta = await pc.AbrirAsync();
        Assert.Equal(id, (long)(await Em(aberta, "SELECT econ.usuario_atual()"))!);

        Assert.Equal("ECON-AUT-02", (await Assert.ThrowsAsync<PostgresException>(() =>
            Fase1AutorizacaoBancoTestes.ComoUsuario(login, "SELECT econ.revogar_dispositivo(@d)", null, ("d", disp)))).Hint);
        Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() =>
            Em(B, "UPDATE econ.dispositivos SET ativo = true WHERE id = @d", ("d", disp)))).SqlState);

        Assert.True((bool)(await Em(B, "SELECT econ.revogar_dispositivo(@d)", ("d", disp)))!);   // administrador
        await Assert.ThrowsAnyAsync<NpgsqlException>(() => Em(aberta, "SELECT econ.usuario_atual()"));   // V021: a conexão aberta é encerrada na hora
        await Assert.ThrowsAsync<RegraNegocioException>(() => pc.AbrirAsync());
        Assert.Equal(0L, (long)(await Em(B, "SELECT count(*) FROM econ.sessoes WHERE dispositivo_id = @d AND encerrada_em IS NULL", ("d", disp)))!);

        // com a senha, o PC entra de novo, mas como outro computador (o revogado não volta)
        Assert.Equal(id, await BancoTeste.EntrarAsync(pc, login, Senha));
        Assert.NotEqual(disp, guarda.Ler()!.Value.Id);
        Assert.False((bool)(await Em(B, "SELECT ativo FROM econ.dispositivos WHERE id = @d", ("d", disp)))!);
    }

    [FatoBanco]
    public async Task Conexoes_do_pool_trocam_de_pessoa_em_paralelo_sem_herdar_identidade()
    {
        var (_, l1) = await Fase1AutorizacaoBancoTestes.UsuarioDoPerfilAsync("Recep");
        var (_, l2) = await Fase1AutorizacaoBancoTestes.UsuarioDoPerfilAsync("Recep");
        await using var pc = new BancoEconcenter(BancoTeste.StringConexao, "PC-TROCA");

        async Task<int[]> RodadaAsync(long esperado) => await Task.WhenAll(Enumerable.Range(0, 12).Select(async _ =>
        {
            await using var con = await pc.AbrirAsync();
            Assert.Equal(esperado, (long)(await Em(con, "SELECT econ.usuario_atual()"))!);
            await Task.Delay(30);
            Assert.Equal(esperado, (long)(await Em(con, "SELECT econ.usuario_atual()"))!);
            return con.ProcessID;
        }));

        var a = await BancoTeste.EntrarAsync(pc, l1, Senha);
        var pidsA = await RodadaAsync(a);
        var b = await BancoTeste.EntrarAsync(pc, l2, Senha);   // outra pessoa no mesmo computador
        var pidsB = await RodadaAsync(b);
        Assert.NotEmpty(pidsA.Intersect(pidsB));                // as mesmas conexões físicas mudaram de pessoa
        Assert.NotEqual(a, b);
    }

    [FatoBanco]
    public async Task Erros_de_senha_desfeitos_com_rollback_contam_para_o_bloqueio()
    {
        var (_, login) = await Fase1AutorizacaoBancoTestes.UsuarioDoPerfilAsync("Recep");
        var resultados = new List<string>();
        for (var i = 0; i < 5; i++)
        {
            await using var con = Crua();
            await con.OpenAsync();
            await using var tx = await con.BeginTransactionAsync();
            await Em(con, "SELECT econ.desafio()");
            resultados.Add(await EntrarComProvaAsync(con, login, RandomNumberGenerator.GetBytes(32)));
            await tx.RollbackAsync();   // o invasor desfaz tudo depois de ver a resposta
        }
        Assert.Equal(["invalido", "invalido", "invalido", "invalido", "bloqueado"], resultados);
        Assert.Equal(0, (int)(await Em(B, "SELECT tentativas_falhas FROM econ.usuarios WHERE login = @l", ("l", login)))!);   // a tabela voltou…

        await using var pc = new BancoEconcenter(BancoTeste.StringConexao, "PC-ROLLBACK");
        Assert.Equal("bloqueado", (await pc.EntrarAsync(login, Senha)).Resultado);                                          // …o contador não

        await Em(B, "SELECT econ.redefinir_senha(id, @h, versao_linha) FROM econ.usuarios WHERE login = @l",          // administrador desbloqueia
            ("h", HashSenha.GerarParaBanco(Senha)), ("l", login));
        Assert.Equal("ok", (await pc.EntrarAsync(login, Senha)).Resultado);
    }

    [FatoBanco]
    public async Task App_nao_le_desafios_contadores_nem_verificador_dos_computadores()
    {
        await using var con = await B.AbrirAsync();
        foreach (var sql in new[]
                 {
                     "SELECT count(*) FROM econ.desafios_conexao", "SELECT econ.consumir_desafio()",
                     "SELECT last_value FROM econ_contadores.falhas_0", "SELECT setval('econ_contadores.falhas_0', 0)",
                     "SELECT nextval('econ_contadores.falhas_0')", "SELECT verificador FROM econ.dispositivos LIMIT 1",
                     "INSERT INTO econ.dispositivos (nome_pc, verificador) VALUES ('X', decode(repeat('00', 32), 'hex'))",
                 })
        {
            await using var c = new NpgsqlCommand(sql, con);
            Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteScalarAsync())).SqlState);
        }
        Assert.True((long)(await Em(con, "SELECT count(nome_pc) FROM econ.dispositivos"))! > 0);
    }
}
