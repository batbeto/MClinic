using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Econcenter.Core.Configuracao;
using Econcenter.Core.Seguranca;
using Econcenter.Dados;
using Econcenter.Dados.Seguranca;
using Npgsql;
using C = Econcenter.Testes.Fase1ComputadorTestes;

namespace Econcenter.Testes;

/// <summary>
/// V021 — sétima auditoria hostil (V020: 4,5). Cada teste é o ataque pedido, com o usuário real do app (econcenter_app):
/// replay de login e de prova do computador depois de ROLLBACK; alteração direta de usuários (até pelo administrador);
/// zerar bloqueio; revogação contra transação REPEATABLE READ já aberta; conexão devolvida ao pool; logins simultâneos;
/// funções privilegiadas chamadas direto sem sessão; credencial do computador com a DPAPI de verdade (Windows).
/// </summary>
public class Fase1PrivilegioMinimoTestes
{
    private static BancoEconcenter B => BancoTeste.Banco;
    private static string Senha => Fase1AutorizacaoBancoTestes.SenhaDeTeste;

    private static async Task<PostgresException> FalhaAsync(Func<Task> f) => await Assert.ThrowsAsync<PostgresException>(f);

    [FatoBanco]
    public async Task Resposta_de_login_usada_e_desfeita_com_rollback_nao_vale_de_novo()
    {
        var (_, login) = await Fase1AutorizacaoBancoTestes.UsuarioDoPerfilAsync("Recep");
        await using var con = C.Crua();
        await con.OpenAsync();
        var prova = await C.ProvaDaSenhaAsync(con, login, Senha);
        await using (var tx = await con.BeginTransactionAsync())
        {
            Assert.Equal("ok", await C.EntrarComProvaAsync(con, login, prova));
            await tx.RollbackAsync();          // o desafio voltaria para a tabela…
        }
        Assert.Equal("invalido", await C.EntrarComProvaAsync(con, login, prova));   // …mas a sequência já andou
        Assert.IsType<DBNull>(await C.Em(con, "SELECT econ.usuario_atual()"));
    }

    [FatoBanco]
    public async Task Prova_do_computador_usada_e_desfeita_com_rollback_nao_vale_de_novo()
    {
        var (_, login) = await Fase1AutorizacaoBancoTestes.UsuarioDoPerfilAsync("Recep");
        var guarda = new GuardaDispositivoMemoria();
        await using var pc = new BancoEconcenter(BancoTeste.StringConexao, "PC-ROLLBACK-DISP");
        pc.UsarGuardaDispositivo(guarda);
        var (id, codigo) = await BancoTeste.EntrarComCodigoAsync(pc, login, Senha);

        await using var con = C.Crua();
        await con.OpenAsync();
        var (_, desafio) = await C.UsarSessaoAsync(con, codigo);
        var prova = ProvaDesafio.Calcular(guarda.Ler()!.Value.Segredo, ProvaDesafio.Dispositivo, desafio!);
        await using (var tx = await con.BeginTransactionAsync())
        {
            Assert.Equal(id, (long)(await C.ProvarAsync(con, codigo, prova))!);
            await tx.RollbackAsync();
        }
        Assert.IsType<DBNull>(await C.ProvarAsync(con, codigo, prova));
        Assert.IsType<DBNull>(await C.Em(con, "SELECT econ.usuario_atual()"));
    }

    [FatoBanco]
    public async Task App_nao_altera_senha_bloqueio_nem_contador_direto_nem_sendo_administrador()
    {
        var (alvo, login) = await Fase1AutorizacaoBancoTestes.UsuarioDoPerfilAsync("Recep");
        await using var con = await B.AbrirAsync();   // administrador dos testes (tem cfg_users)
        foreach (var sql in new[]
                 {
                     "UPDATE econ.usuarios SET tentativas_falhas = 0 WHERE id = @i",
                     "UPDATE econ.usuarios SET bloqueado_ate = NULL WHERE id = @i",
                     "UPDATE econ.usuarios SET senha_hash = 'x' WHERE id = @i",
                     "UPDATE econ.usuarios SET trocar_senha = false WHERE id = @i",
                     "UPDATE econ.usuarios SET senha_alterada_em = now() WHERE id = @i",
                     "UPDATE econ.usuarios SET ultimo_acesso_em = now() WHERE id = @i",
                     "INSERT INTO econ.usuarios (nome, login, senha_hash, perfil_id, tentativas_falhas) VALUES ('X', 'x' || @i, 'x', 0, 0)",
                     "SELECT econ.falhas_gravar(@i, 0)",
                     "SELECT econ.contador_falhas(@i + 100000)",
                 })
        {
            Assert.Equal("42501", (await FalhaAsync(() => C.Em(con, sql, ("i", alvo)))).SqlState);
        }
        // recepção: nem o cadastro (coluna liberada, mas o trigger exige cfg_users), nem senha de outra pessoa
        Assert.Equal("ECON-AUT-02", (await FalhaAsync(() => Fase1AutorizacaoBancoTestes.ComoUsuario(login,
            "UPDATE econ.usuarios SET nome = 'Outro nome' WHERE id = @i", null, ("i", alvo)))).Hint);
        Assert.Equal("ECON-AUT-02", (await FalhaAsync(() => Fase1AutorizacaoBancoTestes.ComoUsuario(login,
            "SELECT econ.redefinir_senha(@i, @h, 1)", null, ("i", BancoTeste.UsuarioId), ("h", HashSenha.GerarParaBanco("qualquer-coisa-1"))))).Hint);
        // a própria senha: só em formato válido, e vale no login seguinte
        Assert.Equal("ECON-AUT-03", (await FalhaAsync(() => Fase1AutorizacaoBancoTestes.ComoUsuario(login,
            "SELECT econ.trocar_minha_senha('pbkdf2-sha256-v$1$a$b')"))).Hint);
        await Fase1AutorizacaoBancoTestes.ComoUsuario(login, "SELECT econ.trocar_minha_senha(@h)", null, ("h", HashSenha.GerarParaBanco("nova-senha-da-recepcao")));
        await using var pc = new BancoEconcenter(BancoTeste.StringConexao, "PC-NOVA-SENHA");
        Assert.Equal("ok", (await pc.EntrarAsync(login, "nova-senha-da-recepcao")).Resultado);
        Assert.Equal("invalido", (await pc.EntrarAsync(login, Senha)).Resultado);
    }

    [FatoBanco]
    public async Task Bloqueio_nao_se_zera_por_fora_e_so_o_administrador_desbloqueia()
    {
        var (alvo, login) = await Fase1AutorizacaoBancoTestes.UsuarioDoPerfilAsync("Recep");
        var (_, colega) = await Fase1AutorizacaoBancoTestes.UsuarioDoPerfilAsync("Recep");
        for (var i = 0; i < 5; i++) await C.EntrarCruAsync(login, RandomNumberGenerator.GetBytes(32));
        await using var pc = new BancoEconcenter(BancoTeste.StringConexao, "PC-BLOQUEIO");
        Assert.Equal("bloqueado", (await pc.EntrarAsync(login, Senha)).Resultado);

        foreach (var sql in new[]
                 {
                     "UPDATE econ.usuarios SET tentativas_falhas = 0, bloqueado_ate = NULL WHERE id = @i",
                     "SELECT econ.falhas_gravar(@i, 0)",
                     "SELECT setval(('econ_contadores.falhas_' || @i)::regclass, 0)",
                 })
            Assert.Equal("42501", (await FalhaAsync(() => Fase1AutorizacaoBancoTestes.ComoUsuario(colega, sql, null, ("i", alvo)))).SqlState);
        Assert.Equal("ECON-AUT-02", (await FalhaAsync(() => Fase1AutorizacaoBancoTestes.ComoUsuario(colega,
            "SELECT econ.redefinir_senha(id, @h, versao_linha) FROM econ.usuarios WHERE id = @i", null,
            ("i", alvo), ("h", HashSenha.GerarParaBanco(Senha))))).Hint);
        Assert.Equal("bloqueado", (await pc.EntrarAsync(login, Senha)).Resultado);

        await C.Em(B, "SELECT econ.redefinir_senha(id, @h, versao_linha) FROM econ.usuarios WHERE id = @i",
            ("i", alvo), ("h", HashSenha.GerarParaBanco(Senha)));
        Assert.Equal("ok", (await pc.EntrarAsync(login, Senha)).Resultado);
    }

    [FatoBanco]
    public async Task Revogar_derruba_transacao_repeatable_read_ja_aberta_no_computador()
    {
        var (_, login) = await Fase1AutorizacaoBancoTestes.UsuarioDoPerfilAsync("Recep");
        var guarda = new GuardaDispositivoMemoria();
        await using var pc = new BancoEconcenter(BancoTeste.StringConexao, "PC-RR");
        pc.UsarGuardaDispositivo(guarda);
        var id = await BancoTeste.EntrarAsync(pc, login, Senha);
        await using var con = await pc.AbrirAsync();
        await using var tx = await con.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead);
        Assert.Equal(id, (long)(await C.Em(con, "SELECT econ.usuario_atual()"))!);   // a foto da transação já tem o computador ativo

        Assert.True((bool)(await C.Em(B, "SELECT econ.revogar_dispositivo(@d)", ("d", guarda.Ler()!.Value.Id)))!);
        await Assert.ThrowsAnyAsync<NpgsqlException>(() => C.Em(con, "SELECT econ.usuario_atual()"));   // conexão encerrada pelo banco
    }

    [FatoBanco]
    public async Task Conexao_fisica_devolvida_ao_pool_volta_sem_identidade_mesmo_fora_do_app()
    {
        var (_, login) = await Fase1AutorizacaoBancoTestes.UsuarioDoPerfilAsync("Recep");
        var cs = new NpgsqlConnectionStringBuilder(BancoTeste.StringConexao)
            { Pooling = true, MaxPoolSize = 1, ApplicationName = "pool-" + Guid.NewGuid().ToString("N")[..8] }.ConnectionString;
        int pid;
        await using (var con = new NpgsqlConnection(cs))
        {
            await con.OpenAsync();
            pid = con.ProcessID;
            Assert.Equal("ok", await C.EntrarComProvaAsync(con, login, await C.ProvaDaSenhaAsync(con, login, Senha)));
            Assert.NotNull(await C.Em(con, "SELECT econ.usuario_atual()") as long?);
        }
        await using (var con = new NpgsqlConnection(cs))   // a mesma conexão física, sem chamar usar_sessao
        {
            await con.OpenAsync();
            Assert.Equal(pid, con.ProcessID);
            Assert.IsType<DBNull>(await C.Em(con, "SELECT econ.usuario_atual()"));
            Assert.False((bool)(await C.Em(con, "SELECT econ.sinal()"))!);
        }
    }

    [FatoBanco]
    public async Task Logins_simultaneos_com_senha_errada_contam_todos()
    {
        var (_, login) = await Fase1AutorizacaoBancoTestes.UsuarioDoPerfilAsync("Recep");
        var r = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => C.EntrarCruAsync(login, RandomNumberGenerator.GetBytes(32))));
        Assert.Equal(4, r.Count(x => x == "invalido"));
        Assert.Equal(4, r.Count(x => x == "bloqueado"));
        await using var pc = new BancoEconcenter(BancoTeste.StringConexao, "PC-SIMULTANEO");
        Assert.Equal("bloqueado", (await pc.EntrarAsync(login, Senha)).Resultado);
    }

    [FatoBanco]
    public async Task Funcoes_privilegiadas_chamadas_direto_sem_sessao_nao_dao_nada()
    {
        await using var con = C.Crua();
        await con.OpenAsync();
        Assert.Equal("ECON-AUT-02", (await FalhaAsync(() => C.Em(con, "SELECT econ.revogar_dispositivo(0)"))).Hint);
        Assert.Equal("ECON-AUT-02", (await FalhaAsync(() => C.Em(con, "SELECT econ.redefinir_senha(0, @h, 1)", ("h", HashSenha.GerarParaBanco("x-qualquer-1"))))).Hint);
        Assert.Equal("ECON-AUT-02", (await FalhaAsync(() => C.Em(con, "SELECT econ.trocar_minha_senha(@h)", ("h", HashSenha.GerarParaBanco("x-qualquer-1"))))).Hint);
        Assert.False((bool)(await C.Em(con, "SELECT econ.sinal()"))!);
        await C.Em(con, "SELECT econ.sair()");
        Assert.IsType<DBNull>(await C.ProvarAsync(con, "codigo-inventado", RandomNumberGenerator.GetBytes(32)));
        var (u, d) = await C.UsarSessaoAsync(con, "codigo-inventado");
        Assert.Null(u);
        Assert.Equal(32, d!.Length);
        // a variável da ligação não dá identidade: só vale junto com a marca gravada pelo banco para esta conexão
        Assert.IsType<DBNull>(await C.Em(con, "SELECT econ.usuario_atual() FROM (SELECT set_config('econ.vinculo', 'qualquer', false)) x"));
        // privilegiadas fora da lista: o app não executa
        foreach (var f in new[] { "econ.tg_usuario_contador()", "econ.vincular_conexao(0, NULL)" })
            Assert.Equal("42501", (await FalhaAsync(() => C.Em(con, "SELECT " + f))).SqlState);
        Assert.IsType<DBNull>(await C.Em(con, "SELECT econ.usuario_atual()"));
    }

    [FatoWindows]
    [SupportedOSPlatform("windows")]
    public void Credencial_do_computador_com_a_dpapi_da_maquina_de_verdade()
    {
        var pasta = Directory.CreateTempSubdirectory("econ-dpapi-").FullName;
        var caminho = Path.Combine(pasta, "dispositivo.dat");
        var g = new GuardaDispositivoArquivo(caminho, new CifradorDpapiMaquina());   // a mesma cifra do Desktop (CifradorDpapi)
        var segredo = ProvaDesafio.NovoSegredo();
        g.Gravar(3, segredo);
        Assert.DoesNotContain(Convert.ToBase64String(segredo), File.ReadAllText(caminho));
        Assert.Equal(segredo, g.Ler()!.Value.Segredo);
        // conteúdo cifrado trocado = computador novo (não quebra o login)
        var partes = File.ReadAllText(caminho).Split(';');
        File.WriteAllText(caminho, $"v1;3;{Convert.ToBase64String(RandomNumberGenerator.GetBytes(200))}");
        Assert.Null(g.Ler());
        Assert.Equal(3, partes.Length);
    }

    [SupportedOSPlatform("windows")]
    private sealed class CifradorDpapiMaquina : ICifradorLocal
    {
        private static readonly byte[] Entropia = "Econcenter.config.ini.v1"u8.ToArray();
        public string Cifrar(string t) => Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(t), Entropia, DataProtectionScope.LocalMachine));
        public string Decifrar(string c) => Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(c), Entropia, DataProtectionScope.LocalMachine));
    }
}

/// <summary>[Fact] só no Windows (DPAPI). Na máquina do desenvolvedor roda; o envio exige "Ignorado: 0".</summary>
public sealed class FatoWindowsAttribute : FactAttribute
{
    public FatoWindowsAttribute()
    {
        if (!OperatingSystem.IsWindows()) Skip = "DPAPI só existe no Windows.";
    }
}
