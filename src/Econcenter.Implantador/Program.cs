// =====================================================================
// Econcenter — Implantador do Banco (somente no SERVIDOR)
//
// Uso interativo:   Econcenter.Implantador.exe
// Uso automático:   Econcenter.Implantador.exe --host localhost --porta 5432 \
//                     --senha-postgres XXX --admin-nome "Creuzelina" --admin-login admin \
//                     --admin-senha YYY --senha-tecnica ZZZ --servidor SERVIDOR \
//                     --saida "C:\ProgramData\Econcenter\config.ini" [--estacao ADMIN-01] [--banco econcenter]
//
// Faz: 1) testa o PostgreSQL  2) cria o banco econcenter  3) aplica/atualiza a
// estrutura (sem perder dados)  4) cria os papéis e a senha do app
// 5) cria o administrador (se ainda não existir)  6) gera o config.ini
// =====================================================================
using Econcenter.Core.Configuracao;
using Econcenter.Core.Seguranca;
using Econcenter.Dados;
using Npgsql;

var a = Argumentos.Ler(args);
Console.OutputEncoding = System.Text.Encoding.UTF8;
Console.WriteLine("Econcenter — Implantador do Banco\n");

var host    = a.Valor("host", "Servidor PostgreSQL", "localhost");
var porta   = int.Parse(a.Valor("porta", "Porta", "5432"));
var supUser = a.Valor("usuario-postgres", "Usuário administrador do PostgreSQL", "postgres");
var supPass = a.Valor("senha-postgres", "Senha do usuário postgres", "", secreto: true);
var banco   = a.Valor("banco", "Nome do banco", "econcenter");

string Conexao(string db) => new NpgsqlConnectionStringBuilder
{
    Host = host, Port = porta, Username = supUser, Password = supPass, Database = db,
    Timeout = 10, ApplicationName = "Econcenter.Implantador",
}.ConnectionString;

// 1) PostgreSQL responde?
Passo(1, "Testando o PostgreSQL");
await using (var con = new NpgsqlConnection(Conexao("postgres")))
{
    await con.OpenAsync();
    Ok($"PostgreSQL {con.PostgreSqlVersion} respondendo");

    // 2) Banco existe?
    Passo(2, $"Banco \"{banco}\"");
    await using var existe = new NpgsqlCommand("SELECT 1 FROM pg_database WHERE datname = @b", con);
    existe.Parameters.AddWithValue("b", banco);
    if (await existe.ExecuteScalarAsync() is null)
    {
        // CREATE DATABASE não aceita parâmetro; nome validado antes
        if (!System.Text.RegularExpressions.Regex.IsMatch(banco, "^[a-z_][a-z0-9_]{0,40}$"))
            throw new InvalidOperationException("Nome de banco inválido.");
        await using var criar = new NpgsqlCommand(
            $"CREATE DATABASE {banco} ENCODING 'UTF8' TEMPLATE template0", con);
        await criar.ExecuteNonQueryAsync();
        Ok("criado (modo: Nova instalação)");
    }
    else Ok("já existe (modo: Atualizar estrutura — os dados são preservados)");
}

await using (var con = new NpgsqlConnection(Conexao(banco)))
{
    await con.OpenAsync();

    // 3) Estrutura
    Passo(3, "Estrutura do banco");
    var antes = await Migrador.VersaoAtualAsync(con);
    var aplicadas = await Migrador.AtualizarAsync(con, new Progress<string>(m => Console.WriteLine("   " + m)));
    var depois = await Migrador.VersaoAtualAsync(con);
    Ok(aplicadas.Count == 0 ? $"já estava na versão {depois}" : $"versão {antes} → {depois}");

    // 4) Papéis
    Passo(4, "Usuário do aplicativo (econcenter_app)");
    // Senha nova só na 1ª instalação ou se pedirem (--nova-senha-app sim).
    // Em "Atualizar estrutura" a senha é mantida e os computadores continuam conectando.
    var trocarSenha = !await Migrador.PapelAppExisteAsync(con) || a.Valor("nova-senha-app", "Gerar senha nova do app? (sim/nao)", "nao") == "sim";
    string? senhaApp = trocarSenha ? HashSenha.GerarSenhaBanco() : null;
    await Migrador.AplicarPapeisAsync(con, senhaApp);
    Ok(trocarSenha ? "senha nova gerada (vai no config.ini)" : "permissões atualizadas, senha mantida");

    // 5) Administrador
    Passo(5, "Administrador do sistema");
    await using (var q = new NpgsqlCommand("SELECT count(*) FROM econ.usuarios WHERE perfil_id = 0 AND ativo", con))
    {
        if ((long)(await q.ExecuteScalarAsync())! > 0) Ok("já existe — mantido");
        else
        {
            var nome  = a.Valor("admin-nome", "Nome do administrador", "Administrador");
            var login = a.Valor("admin-login", "Login do administrador", "admin");
            var senha = a.Valor("admin-senha", "Senha do administrador", "", secreto: true);
            await using var ins = new NpgsqlCommand(
                "INSERT INTO econ.usuarios (nome, login, senha_hash, perfil_id, trocar_senha) " +
                "VALUES (@n, @l, @s, 0, false) RETURNING codigo", con);
            ins.Parameters.AddWithValue("n", nome);
            ins.Parameters.AddWithValue("l", login);
            ins.Parameters.AddWithValue("s", HashSenha.Gerar(senha));
            Ok($"criado: {await ins.ExecuteScalarAsync()} ({login})");
        }
    }

    // 6) config.ini
    Passo(6, "config.ini para os computadores");
    if (senhaApp is null)
    {
        Ok("não foi preciso gerar (senha do app não mudou)");
        return 0;
    }
    var servidor = a.Valor("servidor", "Nome deste computador na rede", Environment.MachineName);
    // Em desenvolvimento o servidor pode ser "localhost"; a estação continua sendo o nome do PC.
    var estacao  = a.Valor("estacao", "Nome da estação neste config.ini", servidor.Equals("localhost", StringComparison.OrdinalIgnoreCase) ? Environment.MachineName : servidor);
    var tecnica  = a.Valor("senha-tecnica", "Senha técnica (corrigir conexão com o banco fora do ar)", "", secreto: true);
    var saida    = a.Valor("saida", "Onde salvar o config.ini", ConfigIni.CaminhoPadrao);
    var cfg = new ConfigIni
    {
        ServidorNome = servidor,
        Porta = porta,
        Banco = banco,
        Usuario = "econcenter_app",
        // "texto:" só neste arquivo de instalação; cada computador cifra (DPAPI) no 1º uso e regrava.
        SenhaArmazenada = ConfigIni.PrefixoTexto + senhaApp,
        EstacaoNome = estacao.ToUpperInvariant(),
        PastaArquivos = $@"\\{servidor}\Econcenter",
        SenhaTecnicaHash = HashSenha.Gerar(tecnica),
    };
    cfg.Salvar(saida);
    Ok($"salvo em {saida}");
}

Console.WriteLine("""

    Pronto! Próximos passos no SERVIDOR (o assistente visual fará isso sozinho):
      • pg_hba.conf e SSL: ver docs/SERVIDOR.md (liberar só a rede da clínica, com hostssl e scram-sha-256)
      • Firewall do Windows: liberar a porta do PostgreSQL só para a rede privada
      • Compartilhar a pasta C:\Econcenter como \\SERVIDOR\Econcenter (PDFs dos laudos)
      • Copiar o config.ini para o Instalador do Cliente de cada computador
    """);
return 0;

static void Passo(int n, string t) => Console.WriteLine($"\n[{n}/6] {t}");
static void Ok(string t) => Console.WriteLine($"   ✔ {t}");

internal sealed class Argumentos(Dictionary<string, string> v)
{
    public static Argumentos Ler(string[] args)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < args.Length - 1; i++)
            if (args[i].StartsWith("--")) d[args[i][2..]] = args[++i];
        return new(d);
    }

    public string Valor(string chave, string pergunta, string padrao, bool secreto = false)
    {
        if (v.TryGetValue(chave, out var x)) return x;
        while (true)
        {
            Console.Write(padrao.Length > 0 && !secreto ? $"{pergunta} [{padrao}]: " : $"{pergunta}: ");
            var r = secreto ? LerSecreto() : Console.ReadLine() ?? "";
            if (r.Length > 0) return r;
            if (padrao.Length > 0) return padrao;
        }
    }

    private static string LerSecreto()
    {
        if (Console.IsInputRedirected) return Console.ReadLine() ?? "";
        var sb = new System.Text.StringBuilder();
        ConsoleKeyInfo k;
        while ((k = Console.ReadKey(true)).Key != ConsoleKey.Enter)
        {
            if (k.Key == ConsoleKey.Backspace && sb.Length > 0) { sb.Length--; Console.Write("\b \b"); }
            else if (!char.IsControl(k.KeyChar)) { sb.Append(k.KeyChar); Console.Write('*'); }
        }
        Console.WriteLine();
        return sb.ToString();
    }
}
