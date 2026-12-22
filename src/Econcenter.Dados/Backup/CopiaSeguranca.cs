using System.Diagnostics;
using Npgsql;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Econcenter.Core.Dominio;
using Econcenter.Dados.Repositorios;

namespace Econcenter.Dados.Backup;

/// <summary>Integrações › Banco de dados e cópias de segurança.</summary>
public sealed class ConfigBackup
{
    /// <summary>"4h" (a cada 4 horas e no fim do dia), "1h" ou "diario" (uma vez por dia, às 20h).</summary>
    public string Frequencia { get; set; } = "4h";
    /// <summary>"30-12" (30 diárias e 12 mensais) ou "60-24".</summary>
    public string Guardar { get; set; } = "30-12";
    /// <summary>Computador que faz as cópias (o SERVIDOR).</summary>
    public string? Estacao { get; set; }
    /// <summary>Pasta das cópias; vazia = {pasta dos arquivos}\Backup (espelhada no Drive pelo app Google Drive para computador).</summary>
    public string? Pasta { get; set; }
    /// <summary>Caminho do pg_dump.exe; vazio = procura em C:\Program Files\PostgreSQL.</summary>
    public string? PgDump { get; set; }
    public bool EnviarAoDrive { get; set; }
    public string? Senha { get; set; }

    public int Diarias => Guardar == "60-24" ? 60 : 30;
    public int Mensais => Guardar == "60-24" ? 24 : 12;
}

public sealed record UltimaCopia(DateTime? Em, string? Arquivo, long Tamanho, string? Erro, bool NoDrive);

/// <summary>
/// Cópia de segurança do banco: pg_dump (formato custom) cifrado com a senha das cópias (AES-256-GCM em blocos de 1 MB,
/// chave PBKDF2-SHA256), gravado na pasta das cópias — que o Google Drive para computador espelha — e, se ligado, enviado
/// também pela API do Drive. O banco em uso nunca fica dentro da pasta do Drive: só as cópias.
/// </summary>
public static class CopiaSeguranca
{
    private const string Tipo = "backup";
    private static readonly byte[] Assinatura = "ECONBK1\n"u8.ToArray();
    private const int Bloco = 1024 * 1024;
    private const int Iteracoes = 300_000;

    // ------------------------------------------------------------------ configuração

    public static async Task<(ConfigBackup Config, Integracao Linha)> ConfigAsync(BancoEconcenter banco, CancellationToken ct = default)
    {
        var i = await IntegracoesRepositorio.LerAsync(banco, Tipo, ct);
        return (new ConfigBackup
        {
            Frequencia = i.Texto("frequencia") ?? "4h", Guardar = i.Texto("guardar") ?? "30-12", Estacao = i.Texto("estacao"), Pasta = i.Texto("pasta"),
            PgDump = i.Texto("pg_dump"), EnviarAoDrive = i.Bool("drive"), Senha = i.Segredo("senha"),
        }, i);
    }

    public static async Task SalvarConfigAsync(BancoEconcenter banco, Integracao atual, ConfigBackup c, CancellationToken ct = default)
    {
        if (c.Senha is { Length: > 0 and < 10 }) throw new RegraNegocioException("A senha das cópias precisa ter pelo menos 10 caracteres.");
        if (atual.Segredo("senha") is null && string.IsNullOrWhiteSpace(c.Senha)) throw new RegraNegocioException("Crie a senha das cópias (guarde em lugar seguro).");
        var config = new JsonObject
        {
            ["frequencia"] = c.Frequencia, ["guardar"] = c.Guardar, ["estacao"] = c.Estacao?.Trim(), ["pasta"] = c.Pasta?.Trim(),
            ["pg_dump"] = c.PgDump?.Trim(), ["drive"] = c.EnviarAoDrive,
        };
        await IntegracoesRepositorio.SalvarAsync(banco, atual, "pg_dump", config, new Dictionary<string, string?> { ["senha"] = c.Senha }, true, ct);
    }

    public static async Task<UltimaCopia> UltimaAsync(BancoEconcenter banco, CancellationToken ct = default)
    {
        var d = await ConfiguracoesRepositorio.ObterAsync(banco, ct);
        DateTime? em = DateTime.TryParse(d.GetValueOrDefault("backup.ultimo_em"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var x) ? x.ToLocalTime() : null;
        return new(em, d.GetValueOrDefault("backup.ultimo_arquivo"), long.TryParse(d.GetValueOrDefault("backup.ultimo_tamanho"), out var t) ? t : 0,
                   d.GetValueOrDefault("backup.ultimo_erro") is { Length: > 0 } e ? e : null, d.GetValueOrDefault("backup.ultimo_drive") == "true");
    }

    /// <summary>Está na hora? (a cada 4 h e às 20 h; a cada 1 h; ou só às 20 h)</summary>
    public static bool NaHora(ConfigBackup c, DateTime? ultima, DateTime agora)
    {
        var fimDoDia = agora.Date.AddHours(20);
        var passouDasVinte = agora >= fimDoDia && (ultima is null || ultima < fimDoDia);
        return c.Frequencia switch
        {
            "1h" => ultima is null || agora - ultima >= TimeSpan.FromHours(1),
            "diario" => passouDasVinte,
            _ => ultima is null || agora - ultima >= TimeSpan.FromHours(4) || passouDasVinte,
        };
    }

    /// <summary>pg_dump mais novo instalado (precisa ser da mesma versão do servidor ou mais nova).</summary>
    public static string? AcharPgDump(string? configurado)
    {
        if (!string.IsNullOrWhiteSpace(configurado) && File.Exists(configurado)) return configurado;
        foreach (var raiz in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"C:\Program Files\PostgreSQL" }.Distinct())
        {
            var pg = raiz.EndsWith("PostgreSQL", StringComparison.OrdinalIgnoreCase) ? raiz : Path.Combine(raiz, "PostgreSQL");
            if (!Directory.Exists(pg)) continue;
            var achado = Directory.GetDirectories(pg)
                .Select(d => (Versao: double.TryParse(Path.GetFileName(d), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0, Exe: Path.Combine(d, "bin", "pg_dump.exe")))
                .Where(x => File.Exists(x.Exe)).OrderByDescending(x => x.Versao).FirstOrDefault();
            if (achado.Exe is not null) return achado.Exe;
        }
        return null;
    }

    // ------------------------------------------------------------------ fazer a cópia

    /// <summary>Faz a cópia agora. Retorna o arquivo gravado. Grava o resultado (ou o erro) em configuracoes.</summary>
    public static async Task<string> FazerAsync(BancoEconcenter banco, ConfigBackup c, string pastaArquivos, Func<string, CancellationToken, Task>? enviarAoDrive = null,
                                                CancellationToken ct = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(c.Senha)) throw new RegraNegocioException("Crie a senha das cópias em Integrações.");
            var exe = AcharPgDump(c.PgDump) ?? throw new RegraNegocioException("Não achei o pg_dump.exe. Informe o caminho em Integrações (pasta bin do PostgreSQL).");
            var pasta = string.IsNullOrWhiteSpace(c.Pasta) ? Path.Combine(pastaArquivos, "Backup") : c.Pasta;
            try { Directory.CreateDirectory(pasta); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new RegraNegocioException($"Não deu para usar a pasta {pasta}."); }

            var temp = Path.Combine(Path.GetTempPath(), $"econ-{Guid.NewGuid():N}.backup");
            try
            {
                await DumpAsync(banco, exe, temp, ct);
                var destino = Path.Combine(pasta, $"econcenter_{DateTime.Now:yyyy-MM-dd_HHmm}.econbk");
                await using (var entrada = File.OpenRead(temp))
                await using (var saida = File.Create(destino + ".parcial"))
                    await CifrarAsync(entrada, saida, c.Senha, ct);
                File.Move(destino + ".parcial", destino, true);
                var tamanho = new FileInfo(destino).Length;
                var noDrive = false;
                string? avisoDrive = null;
                if (c.EnviarAoDrive && enviarAoDrive is not null)
                {
                    try { await enviarAoDrive(destino, ct); noDrive = true; }
                    catch (RegraNegocioException ex) { avisoDrive = "Cópia feita, mas não foi para o Drive: " + ex.Message; }
                }
                Limpar(pasta, c.Diarias, c.Mensais);
                await Registrar(banco, destino, tamanho, avisoDrive, noDrive, ct);
                return destino;
            }
            finally { try { File.Delete(temp); } catch (IOException) { } }
        }
        catch (RegraNegocioException ex)
        {
            await Registrar(banco, null, 0, ex.Message, false, ct);
            throw;
        }
    }

    private static Task Registrar(BancoEconcenter banco, string? arquivo, long tamanho, string? erro, bool noDrive, CancellationToken ct)
    {
        var v = new Dictionary<string, string> { ["backup.ultimo_erro"] = erro ?? "" };
        if (arquivo is not null)
        {
            v["backup.ultimo_em"] = DateTime.UtcNow.ToString("O");
            v["backup.ultimo_arquivo"] = Path.GetFileName(arquivo);
            v["backup.ultimo_tamanho"] = tamanho.ToString(CultureInfo.InvariantCulture);
            v["backup.ultimo_drive"] = noDrive ? "true" : "false";
        }
        return ConfiguracoesRepositorio.SalvarAsync(banco, v, ct);
    }

    public static async Task DumpAsync(BancoEconcenter banco, string exe, string arquivo, CancellationToken ct = default)
    {
        var c = banco.Conexao();
        // V022: o app não lê tudo (RLS por sessão, colunas de segredo fechadas). A cópia usa o papel só de leitura
        // econcenter_copia, cuja senha o banco entrega a esta sessão provada; o pg_dump roda com --enable-row-security.
        string usuarioCopia, senhaCopia;
        await using (var con = await banco.AbrirAsync(ct))
        await using (var q = new NpgsqlCommand("SELECT usuario, senha FROM econ.credencial_copia()", con))
        await using (var r = await q.ExecuteReaderAsync(ct))
        {
            await r.ReadAsync(ct);
            (usuarioCopia, senhaCopia) = (r.GetString(0), r.GetString(1));
        }
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true,
        };
        foreach (var a in new[] { "-h", c.Host!, "-p", c.Port.ToString(CultureInfo.InvariantCulture), "-U", usuarioCopia, "-d", c.Database!,
                                  "-n", "econ", "--enable-row-security", "-Fc", "-Z", "6", "-f", arquivo, "--no-password" })
            psi.ArgumentList.Add(a);
        psi.Environment["PGPASSWORD"] = senhaCopia;
        // mesma exigência do app: TLS conferindo o certificado da clínica
        psi.Environment["PGSSLMODE"] = "verify-full";
        if (!string.IsNullOrEmpty(c.RootCertificate)) psi.Environment["PGSSLROOTCERT"] = c.RootCertificate;
        psi.Environment["PGAPPNAME"] = "Econcenter-backup";
        using var p = Process.Start(psi) ?? throw new RegraNegocioException("Não deu para abrir o pg_dump.");
        var erro = p.StandardError.ReadToEndAsync(ct);
        await p.WaitForExitAsync(ct);
        if (p.ExitCode != 0)
        {
            var e = (await erro).Trim();
            throw new RegraNegocioException(e.Contains("version mismatch", StringComparison.OrdinalIgnoreCase)
                ? "O pg_dump é mais antigo que o servidor. Instale as ferramentas do PostgreSQL da mesma versão."
                : "A cópia falhou: " + (e.Length > 200 ? e[..200] : e));
        }
    }

    /// <summary>Mantém as N mais novas de cada dia e as M mais novas de cada mês; o resto da pasta sai.</summary>
    public static List<string> Limpar(string pasta, int diarias, int mensais)
    {
        var arquivos = Directory.GetFiles(pasta, "econcenter_*.econbk")
            .Select(f => (Arquivo: f, Em: DateTime.TryParseExact(Path.GetFileNameWithoutExtension(f)["econcenter_".Length..], "yyyy-MM-dd_HHmm", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var d) ? d : File.GetLastWriteTime(f)))
            .OrderByDescending(x => x.Em).ToList();
        var manter = new HashSet<string>();
        foreach (var g in arquivos.GroupBy(x => x.Em.Date).Take(diarias)) manter.Add(g.First().Arquivo);
        foreach (var g in arquivos.GroupBy(x => (x.Em.Year, x.Em.Month)).Take(mensais)) manter.Add(g.First().Arquivo);
        var tirados = new List<string>();
        foreach (var (arq, _) in arquivos.Where(x => !manter.Contains(x.Arquivo)))
        {
            try { File.Delete(arq); tirados.Add(arq); } catch (IOException) { }
        }
        return tirados;
    }

    // ------------------------------------------------------------------ cifra (formato .econbk)

    /// <summary>ECONBK1 | sal (16) | blocos [tamanho (4) | nonce (12) | tag (16) | dados]; o último bloco leva "fim" nos dados associados.</summary>
    public static async Task CifrarAsync(Stream entrada, Stream saida, string senha, CancellationToken ct = default)
    {
        var sal = RandomNumberGenerator.GetBytes(16);
        var chave = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(senha), sal, Iteracoes, HashAlgorithmName.SHA256, 32);
        await saida.WriteAsync(Assinatura, ct);
        await saida.WriteAsync(sal, ct);
        using var aes = new AesGcm(chave, 16);
        var buf = new byte[Bloco];
        var proximo = new byte[Bloco];
        var n = await LerTudo(entrada, buf, ct);
        long indice = 0;
        while (true)
        {
            var m = n == Bloco ? await LerTudo(entrada, proximo, ct) : 0;
            var ultimo = m == 0;
            var nonce = RandomNumberGenerator.GetBytes(12);
            var tag = new byte[16];
            var cifrado = new byte[n];
            aes.Encrypt(nonce, buf.AsSpan(0, n), cifrado, tag, Aad(indice, ultimo));
            await saida.WriteAsync(BitConverter.GetBytes(n), ct);
            await saida.WriteAsync(nonce, ct);
            await saida.WriteAsync(tag, ct);
            await saida.WriteAsync(cifrado, ct);
            if (ultimo) break;
            (buf, proximo, n) = (proximo, buf, m);
            indice++;
        }
    }

    /// <summary>Abre uma cópia (.econbk) e devolve o .backup que o pg_restore entende. Senha errada ou arquivo cortado = erro claro.</summary>
    public static async Task DecifrarAsync(Stream entrada, Stream saida, string senha, CancellationToken ct = default)
    {
        var cab = new byte[Assinatura.Length + 16];
        if (await LerTudo(entrada, cab, ct) != cab.Length || !cab.AsSpan(0, Assinatura.Length).SequenceEqual(Assinatura))
            throw new RegraNegocioException("Este arquivo não é uma cópia do sistema (.econbk).");
        var chave = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(senha), cab.AsSpan(Assinatura.Length).ToArray(), Iteracoes, HashAlgorithmName.SHA256, 32);
        using var aes = new AesGcm(chave, 16);
        var cabBloco = new byte[4 + 12 + 16];
        long indice = 0;
        while (true)
        {
            if (await LerTudo(entrada, cabBloco, ct) != cabBloco.Length) throw new RegraNegocioException("A cópia está incompleta (arquivo cortado).");
            var n = BitConverter.ToInt32(cabBloco, 0);
            if (n < 0 || n > Bloco) throw new RegraNegocioException("A cópia está corrompida.");
            var cifrado = new byte[n];
            if (await LerTudo(entrada, cifrado, ct) != n) throw new RegraNegocioException("A cópia está incompleta (arquivo cortado).");
            var claro = new byte[n];
            var ultimo = entrada.Position == entrada.Length;
            try { aes.Decrypt(cabBloco.AsSpan(4, 12), cifrado, cabBloco.AsSpan(16, 16), claro, Aad(indice, ultimo)); }
            catch (AuthenticationTagMismatchException) { throw new RegraNegocioException("Senha das cópias errada (ou arquivo alterado)."); }
            await saida.WriteAsync(claro, ct);
            if (ultimo) break;
            indice++;
        }
    }

    private static byte[] Aad(long indice, bool ultimo) => [.. BitConverter.GetBytes(indice), (byte)(ultimo ? 1 : 0)];

    private static async Task<int> LerTudo(Stream s, byte[] buf, CancellationToken ct)
    {
        var total = 0;
        while (total < buf.Length)
        {
            var n = await s.ReadAsync(buf.AsMemory(total), ct);
            if (n == 0) break;
            total += n;
        }
        return total;
    }
}
