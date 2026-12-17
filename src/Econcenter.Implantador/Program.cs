// =====================================================================
// Econcenter — Implantador do Banco (somente no SERVIDOR)
//
// Sem argumentos: abre o assistente visual de 6 passos (protótipo ImplantadorBanco):
//   Início · PostgreSQL · Banco e rede · Administrador · Instalação · Pronto
// Linha de comando (desenvolvimento e automação), como antes:
//   Econcenter.Implantador.exe --host localhost --porta 5432 --senha-postgres XXX --admin-nome "Creuzelina" \
//     --admin-login admin --admin-senha YYY --senha-tecnica ZZZ --servidor SERVIDOR \
//     --saida "C:\ProgramData\Econcenter\config.ini" [--estacao ADMIN-01] [--banco econcenter] [--nova-senha-app sim|nao]
//   O que faltar é perguntado no terminal, só quando for preciso.
// Base de conhecimento dos laudos (modelos, palavras-chave, conclusões; nada de paciente ou financeiro):
//   carregada sozinha na implantação e na atualização (só acrescenta o que falta). Opções:
//   --conhecimento <arquivo.json>   usa outro pacote no lugar do que vem dentro do Implantador
//   --sem-conhecimento sim          não carrega
//   --exportar-conhecimento <arquivo.json>   só gera o pacote a partir do --banco indicado (ex.: o de desenvolvimento) e sai
// =====================================================================
using System.Runtime.InteropServices;
using Econcenter.Core.Configuracao;

namespace Econcenter.Implantador;

public static class Program
{
    [DllImport("kernel32.dll")] private static extern bool FreeConsole();

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            FreeConsole();   // o assistente é janela: some o terminal
            if (!PostgresLocal.Administrador())
            {
                // Instalar o PostgreSQL, firewall e pasta compartilhada exigem administrador: reabre pedindo permissão
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" });
                }
                catch (System.ComponentModel.Win32Exception) { /* a pessoa recusou */ }
                return 0;
            }
            var app = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnMainWindowClose };
            return app.Run(new JanelaAssistente());
        }
        try { return LinhaDeComando(args).GetAwaiter().GetResult(); }
        catch (Exception ex) when (ex is Npgsql.NpgsqlException or InvalidOperationException or IOException)
        {
            Console.Error.WriteLine($"\n✖ {ex.Message}");
            return 1;
        }
    }

    private static async Task<int> LinhaDeComando(string[] args)
    {
        var a = Argumentos.Ler(args);
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        Console.WriteLine("Econcenter — Implantador do Banco\n");
        var o = new OpcoesImplantacao
        {
            Host = a.Valor("host", "Servidor PostgreSQL", "localhost"),
            Porta = int.Parse(a.Valor("porta", "Porta", "5432")),
            UsuarioPostgres = a.Valor("usuario-postgres", "Usuário administrador do PostgreSQL", "postgres"),
            SenhaPostgres = a.Valor("senha-postgres", "Senha do usuário postgres", "", secreto: true),
            Banco = a.Valor("banco", "Nome do banco", "econcenter"),
            AdminNome = a.Opcional("admin-nome") ?? "Administrador",
            AdminLogin = a.Opcional("admin-login") ?? "admin",
            AdminSenha = a.Opcional("admin-senha") ?? "",
            SenhaUsuarioTestes = a.Opcional("usuario-testes-senha"),
            SenhaTecnica = a.Opcional("senha-tecnica") ?? "",
            Servidor = a.Opcional("servidor") ?? Environment.MachineName,
            Estacao = a.Opcional("estacao"),
            SaidasConfig = [a.Opcional("saida") ?? ConfigIni.CaminhoPadrao],
            NovaSenhaApp = a.Opcional("nova-senha-app") == "sim",
            Perguntar = (pergunta, secreto) => a.Valor("__" + pergunta, pergunta, "", secreto),
            ArquivoConhecimento = a.Opcional("conhecimento"),
            CarregarConhecimento = a.Opcional("sem-conhecimento") != "sim",
        };
        var imp = new Implantacao(o);
        if (a.Opcional("exportar-conhecimento") is { } destino)
        {
            Console.WriteLine($"✔ Base de conhecimento gravada em {await imp.ExportarConhecimentoAsync(destino)}");
            return 0;
        }
        var tarefas = imp.Tarefas();
        await imp.ExecutarAsync(new ProgressoSincrono<(int Indice, bool Concluida, string? Detalhe)>(p =>
        {
            if (!p.Concluida) Console.WriteLine($"\n[{p.Indice + 1}/{tarefas.Count}] {tarefas[p.Indice].Titulo}");
            else Console.WriteLine($"   ✔ {p.Detalhe}");
        }));
        Console.WriteLine("""

            Pronto! Se este for o SERVIDOR da clínica, use o assistente visual (sem argumentos) para liberar a rede,
            o firewall e a pasta compartilhada — ou veja docs/SERVIDOR.md.
            """);
        return 0;
    }
}

/// <summary>IProgress que chama na hora (no terminal a ordem das linhas importa).</summary>
internal sealed class ProgressoSincrono<T>(Action<T> acao) : IProgress<T>
{
    public void Report(T value) => acao(value);
}

internal sealed class Argumentos(Dictionary<string, string> v)
{
    public static Argumentos Ler(string[] args)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < args.Length - 1; i++)
            if (args[i].StartsWith("--")) d[args[i][2..]] = args[++i];
        return new(d);
    }

    public string? Opcional(string chave) => v.TryGetValue(chave, out var x) ? x : null;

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
