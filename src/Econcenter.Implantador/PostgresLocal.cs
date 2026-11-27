using System.Diagnostics;
using System.Security.Principal;
using Microsoft.Win32;

namespace Econcenter.Implantador;

/// <summary>PostgreSQL instalado neste computador (registro do instalador oficial EDB).</summary>
public sealed record PostgresInstalado(string Versao, string Pasta, string? PastaDados, string? Servico, int Porta);

/// <summary>Coisas do Windows do SERVIDOR: PostgreSQL local, serviço, firewall, pasta compartilhada.</summary>
public static class PostgresLocal
{
    /// <summary>Instalações do PostgreSQL achadas no registro (a mais nova primeiro).</summary>
    public static List<PostgresInstalado> Detectar()
    {
        var l = new List<PostgresInstalado>();
        using var raiz = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\PostgreSQL\Installations");
        if (raiz is null) return l;
        foreach (var nome in raiz.GetSubKeyNames())
        {
            using var k = raiz.OpenSubKey(nome);
            if (k is null) continue;
            var servico = k.GetValue("Service ID") as string;
            var porta = 5432;
            if (servico is not null)
            {
                using var s = Registry.LocalMachine.OpenSubKey($@"SOFTWARE\PostgreSQL\Services\{servico}");
                if (s?.GetValue("Port") is int p) porta = p;
            }
            l.Add(new(k.GetValue("Version") as string ?? nome, k.GetValue("Base Directory") as string ?? "", k.GetValue("Data Directory") as string, servico, porta));
        }
        return l.OrderByDescending(x => Version.TryParse(x.Versao.Split(' ')[0], out var v) ? v : new Version()).ToList();
    }

    /// <summary>Instalador oficial do PostgreSQL que vem junto (pasta "redist" ao lado do implantador).</summary>
    public static string? InstaladorJunto()
    {
        var pasta = Path.Combine(AppContext.BaseDirectory, "redist");
        return Directory.Exists(pasta) ? Directory.GetFiles(pasta, "postgresql-*-windows-x64.exe").OrderDescending().FirstOrDefault() : null;
    }

    /// <summary>Instala sem perguntas (modo unattended do instalador EDB), só servidor e ferramentas de linha de comando.</summary>
    public static async Task InstalarAsync(string instalador, string senha, int porta, string pastaDados, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(pastaDados)!);
        var psi = new ProcessStartInfo(instalador) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in new[]
                 {
                     "--mode", "unattended", "--unattendedmodeui", "none", "--superpassword", senha, "--serverport", porta.ToString(),
                     "--datadir", pastaDados, "--enable-components", "server,commandlinetools", "--disable-components", "pgAdmin,stackbuilder",
                     "--locale", "Portuguese, Brazil",
                 })
            psi.ArgumentList.Add(a);
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("Não deu para abrir o instalador do PostgreSQL.");
        await p.WaitForExitAsync(ct);
        if (p.ExitCode != 0) throw new InvalidOperationException($"O instalador do PostgreSQL terminou com erro ({p.ExitCode}).");
    }

    /// <summary>Reinicia o serviço do PostgreSQL (necessário quando muda listen_addresses).</summary>
    public static async Task ReiniciarAsync(string? servico, CancellationToken ct)
    {
        servico ??= Detectar().FirstOrDefault()?.Servico ?? throw new InvalidOperationException("Serviço do PostgreSQL não encontrado.");
        await Executar("net", ["stop", servico], ct, aceitarErro: true);
        await Executar("net", ["start", servico], ct);
    }

    /// <summary>Regra no firewall: porta do PostgreSQL só nas redes privada e de domínio (nunca na pública).</summary>
    public static async Task LiberarFirewallAsync(int porta, CancellationToken ct)
    {
        await Executar("netsh", ["advfirewall", "firewall", "delete", "rule", "name=Econcenter PostgreSQL"], ct, aceitarErro: true);
        await Executar("netsh", ["advfirewall", "firewall", "add", "rule", "name=Econcenter PostgreSQL", "dir=in", "action=allow", "protocol=TCP",
            $"localport={porta}", "profile=private,domain"], ct);
    }

    /// <summary>Cria a pasta dos arquivos e compartilha como \\SERVIDOR\Econcenter (Usuários com alteração; nada de "Todos" no NTFS).</summary>
    public static async Task CompartilharAsync(string pasta, CancellationToken ct)
    {
        Directory.CreateDirectory(pasta);
        await Executar("icacls", [pasta, "/grant", "*S-1-5-32-545:(OI)(CI)M"], ct);   // Usuários: modificar
        var todos = new SecurityIdentifier(WellKnownSidType.WorldSid, null).Translate(typeof(NTAccount)).Value;   // "Todos" no Windows em português
        await Executar("net", ["share", "Econcenter", "/delete", "/y"], ct, aceitarErro: true);
        await Executar("net", ["share", $"Econcenter={pasta}", $"/grant:{todos},CHANGE", "/remark:Laudos e cópias do Econcenter"], ct);
    }

    public static bool Administrador()
    {
        using var id = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
    }

    private static async Task Executar(string exe, string[] args, CancellationToken ct, bool aceitarErro = false)
    {
        var psi = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi) ?? throw new InvalidOperationException($"Não deu para rodar {exe}.");
        var saida = p.StandardOutput.ReadToEndAsync(ct);
        var erro = p.StandardError.ReadToEndAsync(ct);
        await p.WaitForExitAsync(ct);
        if (p.ExitCode != 0 && !aceitarErro)
            throw new InvalidOperationException($"{exe} falhou: {((await erro).Trim() is { Length: > 0 } e ? e : (await saida).Trim())}");
    }
}
