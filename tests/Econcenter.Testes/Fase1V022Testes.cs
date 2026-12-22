using System.Security.Cryptography;
using Econcenter.Core.Configuracao;
using Econcenter.Core.Seguranca;
using Econcenter.Dados;
using Econcenter.Dados.Backup;
using Econcenter.Dados.Implantacao;
using Econcenter.Dados.Seguranca;
using Npgsql;
using C = Econcenter.Testes.Fase1ComputadorTestes;

namespace Econcenter.Testes;

/// <summary>
/// V022 — correções da auditoria V020+V021. Cada teste reproduz o ataque confirmado e mostra que agora falha, com o
/// usuário real do app (econcenter_app) e TLS, contra PostgreSQL 16; e que o caminho legítimo continua funcionando.
/// </summary>
public class Fase1V022Testes
{
    private static BancoEconcenter B => BancoTeste.Banco;
    private static string Senha => Fase1AutorizacaoBancoTestes.SenhaDeTeste;
    private static async Task<PostgresException> FalhaAsync(Func<Task> f) => await Assert.ThrowsAsync<PostgresException>(f);

    private static async Task<int> LinhasAsync(NpgsqlConnection con, string sql, params (string, object?)[] p)
    {
        await using var c = new NpgsqlCommand(sql, con);
        foreach (var (n, v) in p) c.Parameters.AddWithValue(n, v ?? DBNull.Value);
        return await c.ExecuteNonQueryAsync();
    }

    // ------------------------------------------------------------------ P1-01 configurações de segurança

    [FatoBanco]
    public async Task P1_01_sem_login_ou_sem_permissao_nao_mexe_nas_configuracoes_de_seguranca()
    {
        const string ler = "SELECT valor FROM econ.configuracoes WHERE chave = 'seguranca.tentativas_bloqueio'";
        var antes = (string)(await C.Em(B, ler))!;
        await using (var crua = C.Crua())
        {
            await crua.OpenAsync();
            Assert.Equal(0, await LinhasAsync(crua, "UPDATE econ.configuracoes SET valor = '50' WHERE chave = 'seguranca.tentativas_bloqueio'"));
            Assert.Equal("42501", (await FalhaAsync(() => LinhasAsync(crua,
                "INSERT INTO econ.configuracoes (chave, valor) VALUES ('seguranca.nova_' || md5(random()::text), '1')"))).SqlState);
            Assert.Equal(antes, (string)(await C.Em(crua, ler))!);   // a tela de entrada continua lendo
        }
        var (_, recep) = await Fase1AutorizacaoBancoTestes.UsuarioDoPerfilAsync("Recep");
        Assert.Equal(0L, Convert.ToInt64(await Fase1AutorizacaoBancoTestes.ComoUsuario(recep,
            "WITH x AS (UPDATE econ.configuracoes SET valor = '50' WHERE chave = 'seguranca.tentativas_bloqueio' RETURNING 1) SELECT count(*) FROM x")));
        Assert.Equal(1L, Convert.ToInt64(await Fase1AutorizacaoBancoTestes.ComoUsuario(recep, """
            WITH x AS (UPDATE econ.configuracoes SET valor = valor
                        WHERE chave = (SELECT min(chave) FROM econ.configuracoes WHERE chave NOT LIKE 'seguranca.%') RETURNING 1)
            SELECT count(*) FROM x
            """)));   // configuração comum, com sessão: continua
        Assert.Equal(antes, (string)(await C.Em(B, ler))!);
    }

    [FatoBanco]
    public async Task P1_01_limites_do_bloqueio_sao_fixos_no_banco_mesmo_com_configuracao_afrouxada()
    {
        var (uid, login) = await Fase1AutorizacaoBancoTestes.UsuarioDoPerfilAsync("Recep");
        await using var adm = await B.AbrirAsync();
        await using var tx = await adm.BeginTransactionAsync();   // a mudança fica só nesta transação (não afeta outros testes)
        await LinhasAsync(adm, "UPDATE econ.configuracoes SET valor = '50' WHERE chave = 'seguranca.tentativas_bloqueio'");
        await LinhasAsync(adm, "UPDATE econ.configuracoes SET valor = '1' WHERE chave = 'seguranca.bloqueio_minutos'");
        var r = new List<string>();
        for (var i = 0; i < 11; i++)
        {
            await C.Em(adm, "SELECT econ.desafio()");
            r.Add((string)(await C.Em(adm, "SELECT resultado FROM econ.entrar(@l, @p, 'PC-LIMITE', NULL, NULL, NULL, NULL)",
                ("l", login), ("p", RandomNumberGenerator.GetBytes(32))))!);
        }
        Assert.Equal(9, r.Take(9).Count(x => x == "invalido"));
        Assert.Equal("bloqueado", r[9]);    // o 10º erro bloqueia, não o 50º
        Assert.Equal("bloqueado", r[10]);
        var minutos = Convert.ToDouble(await C.Em(adm, "SELECT extract(epoch FROM bloqueado_ate - now()) / 60 FROM econ.usuarios WHERE id = @i", ("i", uid)));
        Assert.InRange(minutos, 4.5, 5.5);   // mínimo de 5 minutos, não 1
        await tx.RollbackAsync();
    }

    // ------------------------------------------------------------------ P1-02 RLS e identidade

    [FatoBanco]
    public async Task P1_02_sem_sessao_provada_nao_le_nem_grava_dados_clinicos()
    {
        var comSessao = Convert.ToInt64(await C.Em(B, "SELECT count(*) FROM econ.pacientes"));
        Assert.True(comSessao > 0);
        await using var crua = C.Crua();
        await crua.OpenAsync();
        Assert.IsType<DBNull>(await C.Em(crua, "SELECT econ.usuario_atual()"));
        Assert.Equal(0L, Convert.ToInt64(await C.Em(crua, "SELECT count(*) FROM econ.pacientes")));
        Assert.Equal(0L, Convert.ToInt64(await C.Em(crua, "SELECT count(*) FROM econ.laudo_linhas")));
        Assert.Equal(0L, Convert.ToInt64(await C.Em(crua, "SELECT count(*) FROM econ.integracoes")));
        Assert.Equal(0, await LinhasAsync(crua, "UPDATE econ.laudo_linhas SET texto_final = 'ALTERADO SEM LOGIN'"));
        Assert.Equal(0, await LinhasAsync(crua, "UPDATE econ.pacientes SET nome = nome"));
        Assert.Equal("42501", (await FalhaAsync(() => LinhasAsync(crua, "INSERT INTO econ.auditoria (tabela, registro_id, acao) VALUES ('x', '1', 'INSERT')"))).SqlState);
    }

    [FatoBanco]
    public async Task P1_02_toda_tabela_tem_rls_e_politica()
    {
        var sem = new List<string>();
        await using (var con = await B.AbrirAsync())
        await using (var c = new NpgsqlCommand("""
            SELECT c.relname FROM pg_class c WHERE c.relnamespace = 'econ'::regnamespace AND c.relkind = 'r'
               AND (NOT c.relrowsecurity OR (NOT EXISTS (SELECT 1 FROM pg_policy p WHERE p.polrelid = c.oid) AND c.relname <> 'segredo_copia'))
            """, con))
        await using (var r = await c.ExecuteReaderAsync())
            while (await r.ReadAsync()) sem.Add(r.GetString(0));
        Assert.Empty(sem);
    }

    [FatoBanco]
    public async Task P1_02_identidade_nao_se_forja_por_variavel_opcao_de_conexao_nem_marca()
    {
        var cs = new NpgsqlConnectionStringBuilder(BancoTeste.StringConexao)
            { Pooling = false, Options = $"-c econ.vinculo=forjado -c econ.usuario_id={BancoTeste.UsuarioId}" }.ConnectionString;
        await using (var con = new NpgsqlConnection(cs))
        {
            await con.OpenAsync();
            Assert.IsType<DBNull>(await C.Em(con, "SELECT econ.usuario_atual()"));
            Assert.Equal(0L, Convert.ToInt64(await C.Em(con, "SELECT count(*) FROM econ.pacientes")));
        }
        // nem com sessão o app lê a marca das ligações (com ela, uma conexão devolvida ao pool poderia se religar)
        Assert.Equal("42501", (await FalhaAsync(() => C.Em(B, "SELECT marca FROM econ.conexoes_autenticadas WHERE pid = pg_backend_pid()"))).SqlState);
    }

    // ------------------------------------------------------------------ P1-02 celulares

    [FatoBanco]
    public async Task P1_02_celular_so_por_funcao_com_permissao_e_sem_reativar()
    {
        await using (var crua = C.Crua())
        {
            await crua.OpenAsync();
            Assert.Equal("42501", (await FalhaAsync(() => LinhasAsync(crua,
                "INSERT INTO econ.celulares (usuario_id, nome, token_hash) VALUES (0, 'plantado', 'x')"))).SqlState);
            Assert.Equal("ECON-AUT-02", (await FalhaAsync(() => C.Em(crua, "SELECT econ.celular_autorizar(0, 'plantado', @c)",
                ("c", new string('a', 64))))).Hint);
        }
        var (_, recep) = await Fase1AutorizacaoBancoTestes.UsuarioDoPerfilAsync("Recep");
        Assert.Equal("ECON-AUT-02", (await FalhaAsync(() => Fase1AutorizacaoBancoTestes.ComoUsuario(recep,
            "SELECT econ.celular_autorizar(0, 'plantado', @c)", null, ("c", new string('b', 64))))).Hint);
        // quem pode (cfg_sens) autoriza pelo caminho do app
        var (cel, _) = await Econcenter.Dados.Celular.CelularesRepositorio.AutorizarAsync(B, BancoTeste.UsuarioId, "Celular V022", "https://teste.local");
        Assert.Equal("42501", (await FalhaAsync(() => C.Em(B, "UPDATE econ.celulares SET ativo = true WHERE id = @i", ("i", cel.Id)))).SqlState);
        Assert.Equal("ECON-AUT-02", (await FalhaAsync(() => Fase1AutorizacaoBancoTestes.ComoUsuario(recep,
            "SELECT econ.celular_desativar(@i, @v)", null, ("i", cel.Id), ("v", cel.VersaoLinha)))).Hint);
        await Econcenter.Dados.Celular.CelularesRepositorio.DesativarAsync(B, cel.Id, cel.VersaoLinha);
        Assert.False((bool)(await C.Em(B, "SELECT ativo FROM econ.celulares WHERE id = @i", ("i", cel.Id)))!);
    }

    // ------------------------------------------------------------------ P1-03 TLS

    [FatoBanco]
    public async Task P1_03_conexao_do_app_e_cifrada_e_confere_o_servidor()
    {
        Assert.True((bool)(await C.Em(B, "SELECT ssl FROM pg_stat_ssl WHERE pid = pg_backend_pid()"))!);
        var cs = new NpgsqlConnectionStringBuilder(BancoTeste.StringConexao) { Pooling = false, Timeout = 5 };
        // sem TLS: o servidor recusa (pg_hba)
        await Assert.ThrowsAnyAsync<NpgsqlException>(() => AbrirAsync(new NpgsqlConnectionStringBuilder(cs.ConnectionString) { SslMode = SslMode.Disable }));
        // certificado de outra autoridade: o app recusa o servidor
        var outra = Path.Combine(Path.GetTempPath(), $"outra-ca-{Guid.NewGuid():N}.crt");
        await File.WriteAllTextAsync(outra, TlsServidor.Gerar(["localhost", cs.Host!]).AutoridadePem);
        await Assert.ThrowsAnyAsync<Exception>(() => AbrirAsync(new NpgsqlConnectionStringBuilder(cs.ConnectionString) { RootCertificate = outra }));
        // nome que não está no certificado (o mesmo servidor pelo IP): o app recusa
        await Assert.ThrowsAnyAsync<Exception>(() => AbrirAsync(new NpgsqlConnectionStringBuilder(cs.ConnectionString) { Host = "127.0.0.1" }));
    }

    private static async Task AbrirAsync(NpgsqlConnectionStringBuilder cs)
    {
        await using var con = new NpgsqlConnection(cs.ConnectionString);
        await con.OpenAsync();
    }

    [Fact]
    public void P1_03_config_ini_sempre_vira_verifyfull_com_o_certificado_ao_lado()
    {
        foreach (var ssl in new[] { "Preferir", "desligado", "disable", "exigir", "" })
        {
            var cfg = ConfigIni.Interpretar($"[Servidor]\nNome=SERVIDOR\nSenha=texto:x\nSSL={ssl}\n") with { Pasta = "/pasta/da/config" };
            var b = new NpgsqlConnectionStringBuilder(BancoEconcenter.MontarStringConexao(cfg, new SemCifra()));
            Assert.Equal(SslMode.VerifyFull, b.SslMode);
            Assert.Equal(Path.Combine("/pasta/da/config", "servidor-ca.crt"), b.RootCertificate);
        }
        Assert.Contains("Certificado=servidor-ca.crt", new ConfigIni().Gerar());
    }

    private sealed class SemCifra : ICifradorLocal
    {
        public string Cifrar(string t) => t;
        public string Decifrar(string c) => c;
    }

    [Fact]
    public void P1_03_pg_hba_recusa_o_app_sem_tls_antes_de_qualquer_regra_e_e_idempotente()
    {
        const string hba = "local all all trust\nhost    econcenter     econcenter_app   samenet  scram-sha-256   # econcenter-rede\nhost all all 127.0.0.1/32 scram-sha-256\n";
        var novo = TlsServidor.ExigirTlsNoHba(hba);
        var linhas = novo.Split('\n');
        var primeiraHost = Array.FindIndex(linhas, l => l.StartsWith("host", StringComparison.Ordinal));
        Assert.StartsWith("hostnossl all econcenter_app", linhas[primeiraHost]);
        Assert.Contains(linhas, l => l.StartsWith("host    econcenter     econcenter_copia", StringComparison.Ordinal));
        Assert.Equal(novo, TlsServidor.ExigirTlsNoHba(novo));
        var c = TlsServidor.Gerar(["SERVIDOR", "localhost"]);
        using var x = System.Security.Cryptography.X509Certificates.X509Certificate2.CreateFromPem(c.ServidorPem);
        Assert.True(x.MatchesHostname("SERVIDOR"));
        Assert.False(x.MatchesHostname("127.0.0.1"));
    }

    // ------------------------------------------------------------------ P2-01 troca da própria senha

    [FatoBanco]
    public async Task P2_01_troca_da_senha_exige_a_senha_atual_exceto_a_provisoria_logo_depois_de_entrar()
    {
        var (_, login) = await Fase1AutorizacaoBancoTestes.UsuarioDoPerfilAsync("Recep");   // nasce com troca obrigatória
        await using var pc = new BancoEconcenter(BancoTeste.StringConexao, "PC-TROCA-SENHA");
        Assert.Equal("ok", (await pc.EntrarAsync(login, Senha)).Resultado);
        await pc.TrocarMinhaSenhaAsync("segunda-senha-1");   // provisória, logo depois de entrar: sem pedir a atual
        Assert.Equal("ECON-AUT-04", (await FalhaAsync(() => C.Em(pc, "SELECT econ.trocar_minha_senha(@h)",
            ("h", HashSenha.GerarParaBanco("tomei-a-conta-1"))))).Hint);                         // sem a senha atual
        Assert.Equal("ECON-AUT-04", (await FalhaAsync(() => pc.TrocarMinhaSenhaAsync("terceira-senha-1", "chute-errado"))).Hint);
        Assert.Equal("ECON-AUT-03", (await FalhaAsync(() => C.Em(pc, "SELECT econ.trocar_minha_senha(@h)",
            ("h", HashSenhaComVoltas("x-qualquer-1", 100000))))).Hint);                          // voltas abaixo do piso
        await pc.TrocarMinhaSenhaAsync("terceira-senha-1", "segunda-senha-1");
        await using var outro = new BancoEconcenter(BancoTeste.StringConexao, "PC-TROCA-2");
        Assert.Equal("ok", (await outro.EntrarAsync(login, "terceira-senha-1")).Resultado);
        Assert.Equal("invalido", (await outro.EntrarAsync(login, "segunda-senha-1")).Resultado);
    }

    private static string HashSenhaComVoltas(string senha, int voltas)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var k = Rfc2898DeriveBytes.Pbkdf2(senha, salt, voltas, HashAlgorithmName.SHA256, 32);
        return $"pbkdf2-sha256-v${voltas}${Convert.ToBase64String(salt)}${Convert.ToBase64String(SHA256.HashData(k))}";
    }

    // ------------------------------------------------------------------ P2-02 revogação

    [FatoBanco]
    public async Task P2_02_prova_durante_revogacao_espera_e_e_recusada_mesmo_em_repeatable_read()
    {
        var (_, login) = await Fase1AutorizacaoBancoTestes.UsuarioDoPerfilAsync("Recep");
        var guarda = new GuardaDispositivoMemoria();
        await using var pc = new BancoEconcenter(BancoTeste.StringConexao, "PC-CORRIDA");
        pc.UsarGuardaDispositivo(guarda);
        var (id, codigo) = await BancoTeste.EntrarComCodigoAsync(pc, login, Senha);
        var disp = guarda.Ler()!.Value;

        await using var adm = await B.AbrirAsync();
        await using var txAdm = await adm.BeginTransactionAsync();
        Assert.True((bool)(await C.Em(adm, "SELECT econ.revogar_dispositivo(@d)", ("d", disp.Id)))!);   // ainda sem COMMIT

        await using var vitima = C.Crua();
        await vitima.OpenAsync();
        await using var txV = await vitima.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead);
        var (_, desafio) = await C.UsarSessaoAsync(vitima, codigo);
        var prova = C.ProvarAsync(vitima, codigo, ProvaDesafio.Calcular(disp.Segredo, ProvaDesafio.Dispositivo, desafio!));
        await Task.Delay(800);
        Assert.False(prova.IsCompleted);            // espera a revogação terminar
        await txAdm.CommitAsync();
        object? r;
        try { r = await prova; }
        catch (PostgresException ex) { r = ex.SqlState; }
        Assert.True(r is DBNull || (r is string s && s == "40001"), $"a prova não pode valer depois da revogação (veio {r})");
        Assert.NotEqual((object)id, r);
    }

    [FatoBanco]
    public async Task P2_02_revogacao_desfeita_deixa_o_computador_funcionando()
    {
        var (_, login) = await Fase1AutorizacaoBancoTestes.UsuarioDoPerfilAsync("Recep");
        var guarda = new GuardaDispositivoMemoria();
        await using var pc = new BancoEconcenter(BancoTeste.StringConexao, "PC-DESFEITA");
        pc.UsarGuardaDispositivo(guarda);
        var id = await BancoTeste.EntrarAsync(pc, login, Senha);
        await using (var adm = await B.AbrirAsync())
        await using (var tx = await adm.BeginTransactionAsync())
        {
            await C.Em(adm, "SELECT econ.revogar_dispositivo(@d)", ("d", guarda.Ler()!.Value.Id));
            await tx.RollbackAsync();
        }
        Assert.Equal(id, (long)(await C.Em(pc, "SELECT econ.usuario_atual()"))!);   // reconecta pelo pool e prova de novo
    }

    // ------------------------------------------------------------------ P2-03 bloqueio por origem

    [FatoBanco]
    public async Task P2_03_bloqueio_de_fora_nao_tranca_o_administrador_no_computador_dele()
    {
        var (_, adminLogin) = await Fase1AutorizacaoBancoTestes.UsuarioDoPerfilAsync("Admin");
        await using var pcDoAdmin = new BancoEconcenter(BancoTeste.StringConexao, "PC-DO-ADMIN");
        Assert.Equal("ok", (await pcDoAdmin.EntrarAsync(adminLogin, Senha)).Resultado);

        // atacante sem computador conhecido do administrador: 5 erros
        var r = new List<string>();
        for (var i = 0; i < 5; i++) r.Add(await C.EntrarCruAsync(adminLogin, RandomNumberGenerator.GetBytes(32)));
        Assert.Equal("bloqueado", r[^1]);
        // atacante com computador próprio registrado (entrou como recepção) continua no contador "de fora"
        var (_, recep) = await Fase1AutorizacaoBancoTestes.UsuarioDoPerfilAsync("Recep");
        await using var pcAtacante = new BancoEconcenter(BancoTeste.StringConexao, "PC-ATACANTE");
        Assert.Equal("ok", (await pcAtacante.EntrarAsync(recep, Senha)).Resultado);
        Assert.Equal("bloqueado", (await pcAtacante.EntrarAsync(adminLogin, "chute")).Resultado);

        Assert.Equal("ok", (await pcDoAdmin.EntrarAsync(adminLogin, Senha)).Resultado);                 // o administrador entra
        await using var pcNovo = new BancoEconcenter(BancoTeste.StringConexao, "PC-NOVO");
        Assert.Equal("bloqueado", (await pcNovo.EntrarAsync(adminLogin, Senha)).Resultado);             // computador novo: bloqueado
    }

    // ------------------------------------------------------------------ P3-01 corrida (smoke; a prova direta está em poc.py)

    [FatoBanco]
    public async Task P3_01_muitas_conexoes_novas_ao_mesmo_tempo_entram_sem_erro()
    {
        var (_, login) = await Fase1AutorizacaoBancoTestes.UsuarioDoPerfilAsync("Recep");
        var r = await Task.WhenAll(Enumerable.Range(0, 16).Select(async i =>
        {
            await using var pc = new BancoEconcenter(BancoTeste.StringConexao, "PC-PARALELO-" + i);
            return (await pc.EntrarAsync(login, Senha)).Resultado;
        }));
        Assert.All(r, x => Assert.Equal("ok", x));
    }

    // ------------------------------------------------------------------ P3-02 criação de usuário

    [FatoBanco]
    public async Task P3_02_usuario_novo_so_pela_funcao_com_troca_obrigatoria()
    {
        Assert.Equal("42501", (await FalhaAsync(() => C.Em(B,
            "INSERT INTO econ.usuarios (nome, login, senha_hash, perfil_id, trocar_senha) VALUES ('X', 'x' || random(), 'x', 0, false)"))).SqlState);
        Assert.Equal("ECON-AUT-03", (await FalhaAsync(() => C.Em(B, "SELECT econ.criar_usuario('X', 'x' || random(), 'lixo', 2)"))).Hint);
        var (_, recep) = await Fase1AutorizacaoBancoTestes.UsuarioDoPerfilAsync("Recep");
        Assert.Equal("ECON-AUT-02", (await FalhaAsync(() => Fase1AutorizacaoBancoTestes.ComoUsuario(recep,
            "SELECT econ.criar_usuario('X', 'x' || random(), @h, 0)", null, ("h", HashSenha.GerarParaBanco("qualquer-1"))))).Hint);
        var id = (long)(await C.Em(B, "SELECT econ.criar_usuario('Novo', @l, @h, 2)",
            ("l", "novo_" + Guid.NewGuid().ToString("N")[..8]), ("h", HashSenha.GerarParaBanco("qualquer-1"))))!;
        Assert.True((bool)(await C.Em(B, "SELECT trocar_senha AND senha_alterada_em > now() - interval '1 minute' FROM econ.usuarios WHERE id = @i", ("i", id)))!);
    }

    // ------------------------------------------------------------------ cópia de segurança (o fluxo real do app)

    [FatoBanco]
    public async Task Copia_usa_papel_so_de_leitura_e_o_pg_dump_real_funciona()
    {
        await using (var crua = C.Crua())
        {
            await crua.OpenAsync();
            Assert.Equal("ECON-AUT-02", (await FalhaAsync(() => C.Em(crua, "SELECT senha FROM econ.credencial_copia()"))).Hint);
        }
        string usuario, senha;
        await using (var con = await B.AbrirAsync())
        await using (var c = new NpgsqlCommand("SELECT usuario, senha FROM econ.credencial_copia()", con))
        await using (var r = await c.ExecuteReaderAsync())
        {
            await r.ReadAsync();
            (usuario, senha) = (r.GetString(0), r.GetString(1));
        }
        var cs = new NpgsqlConnectionStringBuilder(BancoTeste.StringConexao) { Username = usuario, Password = senha, Pooling = false }.ConnectionString;
        await using (var copia = new NpgsqlConnection(cs))
        {
            await copia.OpenAsync();
            Assert.Equal(Convert.ToInt64(await C.Em(B, "SELECT count(*) FROM econ.pacientes")),
                         Convert.ToInt64(await C.Em(copia, "SELECT count(*) FROM econ.pacientes")));
            Assert.Equal("42501", (await FalhaAsync(() => C.Em(copia, "UPDATE econ.pacientes SET nome = nome"))).SqlState);
            Assert.Equal("42501", (await FalhaAsync(() => C.Em(copia, "SELECT econ.revogar_dispositivo(0)"))).SqlState);
        }
        var exe = CopiaSeguranca.AcharPgDump(null)
                  ?? new[] { "/usr/lib/postgresql/16/bin/pg_dump", "/usr/bin/pg_dump" }.FirstOrDefault(File.Exists)
                  ?? throw new Xunit.Sdk.XunitException("pg_dump não encontrado nesta máquina.");
        var arquivo = Path.Combine(Path.GetTempPath(), $"econ-teste-{Guid.NewGuid():N}.backup");
        await CopiaSeguranca.DumpAsync(B, exe, arquivo);
        Assert.True(new FileInfo(arquivo).Length > 10_000);
        File.Delete(arquivo);
    }
}
