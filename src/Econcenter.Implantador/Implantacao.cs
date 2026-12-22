using System.Diagnostics;
using System.Text.Json.Nodes;
using Econcenter.Core.Configuracao;
using Econcenter.Core.Seguranca;
using Econcenter.Dados;
using Econcenter.Dados.Backup;
using Econcenter.Dados.Conhecimento;
using Econcenter.Dados.Implantacao;
using Npgsql;

namespace Econcenter.Implantador;

/// <summary>O que o assistente (ou a linha de comando) pediu.</summary>
public sealed class OpcoesImplantacao
{
    /// <summary>false = nova instalação; true = atualizar estrutura (sem perder dados).</summary>
    public bool Atualizar { get; set; }
    public string Host { get; set; } = "localhost";
    public int Porta { get; set; } = 5432;
    public string UsuarioPostgres { get; set; } = "postgres";
    public string SenhaPostgres { get; set; } = "";
    public string Banco { get; set; } = "econcenter";

    public bool InstalarPostgres { get; set; }
    public string? InstaladorPostgres { get; set; }
    public string PastaDadosPostgres { get; set; } = @"C:\Econcenter\BancoDeDados";

    public string AdminNome { get; set; } = "Administrador";
    public string AdminLogin { get; set; } = "admin";
    public string AdminSenha { get; set; } = "";
    /// <summary>Só para o banco de testes (tools/implantar-dev.ps1): cria/atualiza o usuário "testes" (Administrador) com esta senha.</summary>
    public string? SenhaUsuarioTestes { get; set; }
    public string SenhaTecnica { get; set; } = "";

    public string Servidor { get; set; } = Environment.MachineName;
    public string? Estacao { get; set; }
    /// <summary>Onde gravar o config.ini (além do C:\ProgramData deste computador, no modo assistente).</summary>
    public List<string> SaidasConfig { get; set; } = [ConfigIni.CaminhoPadrao];
    public bool NovaSenhaApp { get; set; }

    public bool ConfigurarRede { get; set; }
    public bool LiberarFirewall { get; set; }
    public bool CompartilharPasta { get; set; }
    public string PastaArquivosLocal { get; set; } = @"C:\Econcenter\Arquivos";
    public bool CopiasNesteComputador { get; set; }
    /// <summary>Cópia (pg_dump) antes de atualizar a estrutura.</summary>
    public bool CopiaAntes { get; set; } = true;

    /// <summary>
    /// Base de conhecimento dos laudos (exames, estruturas, palavras-chave, modelos, conclusões — nada de paciente ou financeiro):
    /// carrega na implantação e na atualização, só acrescentando o que falta. null = o pacote que vem dentro do Implantador.
    /// </summary>
    public bool CarregarConhecimento { get; set; } = true;
    public string? ArquivoConhecimento { get; set; }

    /// <summary>Linha de comando: pergunta na hora o que faltou (pergunta, secreto) — só quando é preciso.</summary>
    public Func<string, bool, string>? Perguntar { get; set; }
}

/// <summary>Uma tarefa da instalação, como aparece na lista do assistente.</summary>
public sealed record TarefaImplantacao(string Titulo, Func<CancellationToken, Task<string?>> Executar);

/// <summary>
/// Implantação do banco no SERVIDOR, passo a passo (usada pelo assistente visual e pela linha de comando):
/// instala o PostgreSQL se precisar, cria/atualiza o banco, papéis, administrador, rede, firewall, pasta compartilhada e config.ini.
/// </summary>
public sealed class Implantacao(OpcoesImplantacao o)
{
    private string? _senhaApp;
    public int VersaoAntes { get; private set; }
    public int VersaoDepois { get; private set; }
    public List<string> ConfigsGravados { get; } = [];
    public string? CopiaAntesArquivo { get; private set; }

    private string Conexao(string db) => new NpgsqlConnectionStringBuilder
    {
        Host = o.Host, Port = o.Porta, Username = o.UsuarioPostgres, Password = o.SenhaPostgres, Database = db, Timeout = 15,
        ApplicationName = "Econcenter.Implantador",
    }.ConnectionString;

    public List<TarefaImplantacao> Tarefas()
    {
        var t = new List<TarefaImplantacao>();
        if (!o.Atualizar && o.InstalarPostgres)
            t.Add(new("Instalar o PostgreSQL", async ct =>
            {
                await PostgresLocal.InstalarAsync(o.InstaladorPostgres ?? throw new InvalidOperationException("Instalador do PostgreSQL não encontrado."),
                    o.SenhaPostgres, o.Porta, o.PastaDadosPostgres, ct);
                return $"dados em {o.PastaDadosPostgres}";
            }));
        t.Add(new("Conferir o PostgreSQL", async ct =>
        {
            await using var con = new NpgsqlConnection(Conexao("postgres"));
            await con.OpenAsync(ct);
            return $"PostgreSQL {con.PostgreSqlVersion} respondendo";
        }));
        if (o.Atualizar)
        {
            if (o.CopiaAntes) t.Add(new("Fazer cópia de segurança antes de atualizar", CopiaAntesAsync));
            t.Add(new("Conferir a versão atual da estrutura", async ct =>
            {
                await using var con = await Abrir(ct);
                VersaoAntes = await Migrador.VersaoAtualAsync(con, ct);
                return VersaoAntes == 0 ? throw new InvalidOperationException($"O banco {o.Banco} está vazio: use \"Nova instalação\".") : $"versão {VersaoAntes}";
            }));
            t.Add(new($"Aplicar a atualização até a versão {BancoEconcenter.VersaoEsperada}", EstruturaAsync));
            if (o.CarregarConhecimento) t.Add(new("Acrescentar à base de conhecimento o que for novo (modelos, palavras-chave, conclusões)", ConhecimentoAsync));
            t.Add(new("Atualizar as permissões do usuário do aplicativo", PapeisAsync));
            t.Add(new("Ligar a conexão cifrada (TLS) com o certificado da clínica", TlsAsync));
            t.Add(new("Gerar o config.ini", ConfigAsync));
            return t;
        }
        t.Add(new($"Criar o banco {o.Banco}", CriarBancoAsync));
        t.Add(new("Criar as tabelas, chaves, índices e dados iniciais", EstruturaAsync));
        if (o.CarregarConhecimento) t.Add(new("Carregar a base de conhecimento dos laudos (modelos, palavras-chave, conclusões)", ConhecimentoAsync));
        t.Add(new("Criar o usuário do aplicativo (sem poder de apagar)", PapeisAsync));
        t.Add(new("Criar o primeiro administrador", AdministradorAsync));
        if (!string.IsNullOrEmpty(o.SenhaUsuarioTestes)) t.Add(new("Usuário dos testes automáticos", UsuarioTestesAsync));
        if (o.ConfigurarRede) t.Add(new("Aceitar conexões só da rede da clínica", RedeAsync));
        if (o.LiberarFirewall) t.Add(new("Liberar o banco no firewall do Windows (só rede interna)", async ct =>
        {
            await PostgresLocal.LiberarFirewallAsync(o.Porta, ct);
            return $"porta {o.Porta}, redes privada e de domínio";
        }));
        if (o.CompartilharPasta) t.Add(new("Compartilhar a pasta dos laudos na rede", async ct =>
        {
            await PostgresLocal.CompartilharAsync(o.PastaArquivosLocal, ct);
            return $@"{o.PastaArquivosLocal} → \\{o.Servidor}\Econcenter";
        }));
        if (o.CopiasNesteComputador) t.Add(new("Deixar as cópias de segurança neste computador", CopiasAsync));
        t.Add(new("Ligar a conexão cifrada (TLS) com o certificado da clínica", TlsAsync));
        t.Add(new("Gerar o config.ini", ConfigAsync));
        return t;
    }

    private async Task<NpgsqlConnection> Abrir(CancellationToken ct)
    {
        var con = new NpgsqlConnection(Conexao(o.Banco));
        await con.OpenAsync(ct);
        return con;
    }

    private async Task<string?> CriarBancoAsync(CancellationToken ct)
    {
        await using var con = new NpgsqlConnection(Conexao("postgres"));
        await con.OpenAsync(ct);
        await using var existe = new NpgsqlCommand("SELECT 1 FROM pg_database WHERE datname = @b", con);
        existe.Parameters.AddWithValue("b", o.Banco);
        if (await existe.ExecuteScalarAsync(ct) is not null) return "já existia (os dados foram mantidos)";
        if (!System.Text.RegularExpressions.Regex.IsMatch(o.Banco, "^[a-z_][a-z0-9_]{0,40}$")) throw new InvalidOperationException("Nome de banco inválido.");
        await using var criar = new NpgsqlCommand($"CREATE DATABASE {o.Banco} ENCODING 'UTF8' TEMPLATE template0", con);   // nome validado acima
        await criar.ExecuteNonQueryAsync(ct);
        return "criado";
    }

    private async Task<string?> EstruturaAsync(CancellationToken ct)
    {
        await using var con = await Abrir(ct);
        VersaoAntes = await Migrador.VersaoAtualAsync(con, ct);
        var aplicadas = await Migrador.AtualizarAsync(con, null, ct);
        VersaoDepois = await Migrador.VersaoAtualAsync(con, ct);
        return aplicadas.Count == 0 ? $"já estava na versão {VersaoDepois}" : $"versão {VersaoAntes} → {VersaoDepois}";
    }

    /// <summary>Base de conhecimento: só acrescenta o que falta (nunca apaga nem muda o que a clínica já tem).</summary>
    private async Task<string?> ConhecimentoAsync(CancellationToken ct)
    {
        var pacote = o.ArquivoConhecimento is { } arq ? await File.ReadAllTextAsync(arq, ct) : BaseConhecimento.Embutido();
        if (pacote is null) return "este Implantador não trouxe base de conhecimento (nada a carregar)";
        await using var con = await Abrir(ct);
        try { return (await BaseConhecimento.ImportarAsync(con, pacote, ct)).Texto; }
        catch (InvalidDataException ex) { throw new InvalidOperationException("Base de conhecimento: " + ex.Message, ex); }
    }

    /// <summary>Gera o pacote da base de conhecimento a partir deste banco (ex.: o de desenvolvimento, com o que a Dra. ajustou).</summary>
    public async Task<string> ExportarConhecimentoAsync(string arquivo, CancellationToken ct = default)
    {
        await using var con = await Abrir(ct);
        var json = await BaseConhecimento.ExportarAsync(con, $"banco {o.Banco} em {Environment.MachineName}", ct);
        await File.WriteAllTextAsync(arquivo, json + "\n", ct);
        return arquivo;
    }

    private async Task<string?> PapeisAsync(CancellationToken ct)
    {
        await using var con = await Abrir(ct);
        // "Tentar de novo" depois de um erro: reaproveita a senha já gerada, para o config.ini sair com a senha que vale
        var trocar = _senhaApp is not null || !await Migrador.PapelAppExisteAsync(con, ct) || o.NovaSenhaApp;
        _senhaApp ??= trocar ? HashSenha.GerarSenhaBanco() : null;
        await Migrador.AplicarPapeisAsync(con, _senhaApp, ct);
        return trocar ? "senha nova gerada (vai no config.ini)" : "permissões atualizadas, senha mantida";
    }

    private async Task<string?> AdministradorAsync(CancellationToken ct)
    {
        await using var con = await Abrir(ct);
        await using (var q = new NpgsqlCommand("SELECT count(*) FROM econ.usuarios WHERE perfil_id = 0 AND ativo", con))
            if ((long)(await q.ExecuteScalarAsync(ct))! > 0) return "já existia (mantido)";
        if (o.AdminSenha.Length == 0 && o.Perguntar is { } p) o.AdminSenha = p("Senha do administrador", true);
        if (o.AdminSenha.Length < 8) throw new InvalidOperationException("A senha do administrador precisa ter pelo menos 8 caracteres.");
        await using var ins = new NpgsqlCommand(
            "INSERT INTO econ.usuarios (nome, login, senha_hash, perfil_id, trocar_senha) VALUES (@n, @l, @s, 0, false) RETURNING codigo", con);
        ins.Parameters.AddWithValue("n", o.AdminNome.Trim());
        ins.Parameters.AddWithValue("l", o.AdminLogin.Trim().ToLowerInvariant());
        ins.Parameters.AddWithValue("s", HashSenha.GerarParaBanco(o.AdminSenha));
        return $"{await ins.ExecuteScalarAsync(ct)} ({o.AdminLogin.Trim().ToLowerInvariant()})";
    }

    /// <summary>Banco de testes: os testes de integração entram de verdade (V017) com este usuário.</summary>
    private async Task<string?> UsuarioTestesAsync(CancellationToken ct)
    {
        if (!o.Banco.Contains("teste", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("O usuário dos testes só pode ser criado num banco de testes.");
        await using var con = await Abrir(ct);
        var hash = HashSenha.GerarParaBanco(o.SenhaUsuarioTestes!);
        await using (var up = new NpgsqlCommand(
            "UPDATE econ.usuarios SET senha_hash = @s, perfil_id = 0, ativo = true, trocar_senha = false, tentativas_falhas = 0, bloqueado_ate = NULL WHERE login = 'testes'", con))
        {
            up.Parameters.AddWithValue("s", hash);
            if (await up.ExecuteNonQueryAsync(ct) > 0)
            {
                // V020/V021: o contador de erros de senha fica numa sequência (não volta com ROLLBACK); zera junto
                await using var zera = new NpgsqlCommand("SELECT econ.falhas_gravar(id, 0) FROM econ.usuarios WHERE login = 'testes'", con);
                await zera.ExecuteNonQueryAsync(ct);
                return "atualizado (testes)";
            }
        }
        await using var ins = new NpgsqlCommand(
            "INSERT INTO econ.usuarios (nome, login, senha_hash, perfil_id, trocar_senha) VALUES ('Testes automáticos', 'testes', @s, 0, false)", con);
        ins.Parameters.AddWithValue("s", hash);
        await ins.ExecuteNonQueryAsync(ct);
        return "criado (testes)";
    }

    /// <summary>pg_hba (samenet + scram-sha-256) e listen_addresses; reinicia o serviço se mudou o listen.</summary>
    private async Task<string?> RedeAsync(CancellationToken ct)
    {
        string conf, hba;
        await using (var con = new NpgsqlConnection(Conexao("postgres")))
        {
            await con.OpenAsync(ct);
            conf = await Mostrar(con, "config_file", ct);
            hba = await Mostrar(con, "hba_file", ct);
        }
        var textoConf = await File.ReadAllTextAsync(conf, ct);
        var novoConf = ConfigPostgres.EscutarNaRede(textoConf);
        var textoHba = await File.ReadAllTextAsync(hba, ct);
        var novoHba = ConfigPostgres.LiberarRedeLocal(textoHba, o.Banco);
        if (novoHba != textoHba)
        {
            File.Copy(hba, hba + ".antes-econcenter", true);
            await File.WriteAllTextAsync(hba, novoHba, ct);
        }
        var reiniciar = novoConf != textoConf;
        if (reiniciar)
        {
            File.Copy(conf, conf + ".antes-econcenter", true);
            await File.WriteAllTextAsync(conf, novoConf, ct);
            await PostgresLocal.ReiniciarAsync(PostgresLocal.Detectar().FirstOrDefault(p => p.Porta == o.Porta)?.Servico, ct);
        }
        else
        {
            await using var con = new NpgsqlConnection(Conexao("postgres"));
            await con.OpenAsync(ct);
            await using var r = new NpgsqlCommand("SELECT pg_reload_conf()", con);
            await r.ExecuteScalarAsync(ct);
        }
        return reiniciar ? "rede liberada (serviço reiniciado)" : "rede liberada";
    }

    /// <summary>
    /// V022: TLS obrigatório. Gera (uma vez) a autoridade da clínica e o certificado do servidor com os nomes deste computador,
    /// liga o SSL e recusa no pg_hba o app sem TLS. Grava servidor-ca.crt ao lado de cada config.ini gerado
    /// (C:\ProgramData\Econcenter e a pasta Instaladores): o Instalador do Cliente leva o arquivo para cada computador.
    /// </summary>
    private async Task<string?> TlsAsync(CancellationToken ct)
    {
        await using var con = new NpgsqlConnection(Conexao("postgres"));
        await con.OpenAsync(ct);
        var pastaPadrao = Path.GetDirectoryName(ConfigIni.CaminhoPadrao)!;
        var caPadrao = Path.Combine(pastaPadrao, ConfigIni.ArquivoCertificadoPadrao);
        var atual = File.Exists(caPadrao) ? await File.ReadAllTextAsync(caPadrao, ct) : null;
        var nomes = new List<string> { Environment.MachineName, "localhost" };
        if (!o.Servidor.Equals("localhost", StringComparison.OrdinalIgnoreCase)) nomes.Add(o.Servidor);
        try
        {
            var ip = System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties();
            if (!string.IsNullOrWhiteSpace(ip.DomainName)) nomes.Add($"{ip.HostName}.{ip.DomainName}");
        }
        catch (System.Net.NetworkInformation.NetworkInformationException) { }
        var (ca, gerou, detalhe) = await Dados.Implantacao.TlsServidor.AplicarAsync(con, nomes, atual, async pem =>
        {
            // confere de verdade: conexão cifrada, com o certificado conferido pela autoridade nova e pelo nome "localhost"
            var tmp = Path.Combine(Path.GetTempPath(), $"econ-ca-{Guid.NewGuid():N}.crt");
            await File.WriteAllTextAsync(tmp, pem, ct);
            try
            {
                var cs = new NpgsqlConnectionStringBuilder(Conexao("postgres")) { Host = "localhost", SslMode = SslMode.VerifyFull, RootCertificate = tmp, Pooling = false };
                await using var t = new NpgsqlConnection(cs.ConnectionString);
                await t.OpenAsync(ct);
            }
            finally { File.Delete(tmp); }
        }, ct);
        var pastas = o.SaidasConfig.Select(Path.GetDirectoryName).Append(pastaPadrao).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (var pasta in pastas)
        {
            Directory.CreateDirectory(pasta);
            await File.WriteAllTextAsync(Path.Combine(pasta, ConfigIni.ArquivoCertificadoPadrao), ca, ct);
        }
        return detalhe + (gerou ? $" — leve o {ConfigIni.ArquivoCertificadoPadrao} (junto do config.ini) para cada computador" : "");
    }

    private static async Task<string> Mostrar(NpgsqlConnection con, string parametro, CancellationToken ct)
    {
        await using var c = new NpgsqlCommand($"SHOW {parametro}", con);   // parâmetro fixo do código
        return (string)(await c.ExecuteScalarAsync(ct))!;
    }

    /// <summary>Deixa as cópias programadas para este computador (a senha das cópias é criada depois em Integrações).</summary>
    private async Task<string?> CopiasAsync(CancellationToken ct)
    {
        await using var con = await Abrir(ct);
        var estacao = (o.Estacao ?? o.Servidor).ToUpperInvariant();
        var cfg = new JsonObject { ["frequencia"] = "4h", ["guardar"] = "30-12", ["estacao"] = estacao, ["drive"] = false }.ToJsonString();
        await using var up = new NpgsqlCommand(
            "UPDATE econ.integracoes SET configuracao = configuracao || @c::jsonb WHERE tipo = 'backup' AND ativo", con);
        up.Parameters.AddWithValue("c", cfg);
        if (await up.ExecuteNonQueryAsync(ct) == 0)
        {
            await using var ins = new NpgsqlCommand(
                "INSERT INTO econ.integracoes (tipo, provedor, configuracao, habilitada) VALUES ('backup', 'pg_dump', @c::jsonb, true)", con);
            ins.Parameters.AddWithValue("c", cfg);
            await ins.ExecuteNonQueryAsync(ct);
        }
        return $"{estacao}, a cada 4 horas (crie a senha das cópias em Integrações)";
    }

    private async Task<string?> CopiaAntesAsync(CancellationToken ct)
    {
        var exe = CopiaSeguranca.AcharPgDump(null) ?? throw new InvalidOperationException("Não achei o pg_dump.exe para a cópia antes da atualização.");
        var pasta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Econcenter", "AntesDaAtualizacao");
        Directory.CreateDirectory(pasta);
        var arquivo = Path.Combine(pasta, $"{o.Banco}_{DateTime.Now:yyyy-MM-dd_HHmm}.backup");
        var psi = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
        foreach (var a in new[] { "-h", o.Host, "-p", o.Porta.ToString(), "-U", o.UsuarioPostgres, "-d", o.Banco, "-Fc", "-f", arquivo, "--no-password" })
            psi.ArgumentList.Add(a);
        psi.Environment["PGPASSWORD"] = o.SenhaPostgres;
        using var p = Process.Start(psi)!;
        var erro = p.StandardError.ReadToEndAsync(ct);
        await p.WaitForExitAsync(ct);
        if (p.ExitCode != 0) throw new InvalidOperationException("A cópia antes de atualizar falhou: " + (await erro).Trim());
        CopiaAntesArquivo = arquivo;
        return $"{arquivo} ({new FileInfo(arquivo).Length / 1024 / 1024.0:0.0} MB)";
    }

    private Task<string?> ConfigAsync(CancellationToken ct)
    {
        if (_senhaApp is null) return Task.FromResult<string?>("não foi preciso (a senha do app não mudou: os computadores continuam ligados)");
        if (string.IsNullOrEmpty(o.SenhaTecnica) && o.Perguntar is { } p) o.SenhaTecnica = p("Senha técnica (corrigir a conexão com o banco fora do ar)", true);
        var estacao = o.Estacao ?? (o.Servidor.Equals("localhost", StringComparison.OrdinalIgnoreCase) ? Environment.MachineName : o.Servidor);
        var cfg = new ConfigIni
        {
            ServidorNome = o.Servidor, Porta = o.Porta, Banco = o.Banco, Usuario = "econcenter_app",
            // "texto:" só no arquivo de instalação; cada computador cifra (DPAPI) no 1º uso e regrava.
            SenhaArmazenada = ConfigIni.PrefixoTexto + _senhaApp, EstacaoNome = estacao.ToUpperInvariant(),
            PastaArquivos = $@"\\{o.Servidor}\Econcenter",
            SenhaTecnicaHash = HashSenha.Gerar(string.IsNullOrEmpty(o.SenhaTecnica) ? HashSenha.GerarSenhaBanco() : o.SenhaTecnica),
        };
        foreach (var s in o.SaidasConfig.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(s)!);
            cfg.Salvar(s);
            ConfigsGravados.Add(s);
        }
        return Task.FromResult<string?>(string.Join(" e ", ConfigsGravados));
    }

    /// <summary>Roda tudo em ordem. Para no primeiro erro (a tela mostra qual e deixa tentar de novo).</summary>
    public async Task ExecutarAsync(IProgress<(int Indice, bool Concluida, string? Detalhe)> progresso, CancellationToken ct = default)
    {
        var tarefas = Tarefas();
        for (var i = 0; i < tarefas.Count; i++)
        {
            progresso.Report((i, false, null));
            var d = await tarefas[i].Executar(ct);
            progresso.Report((i, true, d));
        }
    }
}
