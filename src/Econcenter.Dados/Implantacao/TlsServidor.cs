using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using Npgsql;

namespace Econcenter.Dados.Implantacao;

/// <summary>
/// V022 — conexão cifrada obrigatória com o servidor conferido (TLS + VerifyFull).
/// O Implantador (no SERVIDOR, como superusuário) cria uma autoridade só da clínica, emite o certificado do servidor com
/// os nomes do computador, liga o SSL do PostgreSQL e recusa no pg_hba qualquer conexão do app (e da cópia) sem TLS.
/// O certificado da autoridade (servidor-ca.crt) vai ao lado do config.ini de cada computador; o app só conecta com
/// SslMode.VerifyFull contra ele. A chave da autoridade não é guardada: trocar o certificado = gerar tudo de novo.
/// </summary>
public static partial class TlsServidor
{
    public const string Marca = "# econcenter-tls";
    public static readonly string[] PapeisSoComTls = ["econcenter_app", "econcenter_copia"];

    public sealed record Certificados(string AutoridadePem, string ServidorPem, string ChavePem);

    /// <summary>Autoridade da clínica (20 anos) + certificado do servidor (10 anos) só para os nomes dados (sem IP).</summary>
    public static Certificados Gerar(IEnumerable<string> nomesDoServidor)
    {
        var nomes = nomesDoServidor.Select(n => n.Trim()).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (nomes.Count == 0) throw new ArgumentException("Informe o nome do servidor.", nameof(nomesDoServidor));
        var agora = DateTimeOffset.UtcNow;

        using var chaveCa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var pedidoCa = new CertificateRequest("CN=Econcenter - autoridade da clinica, O=Econcenter", chaveCa, HashAlgorithmName.SHA256);
        pedidoCa.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
        pedidoCa.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        pedidoCa.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(pedidoCa.PublicKey, false));
        using var ca = pedidoCa.CreateSelfSigned(agora.AddDays(-1), agora.AddYears(20));

        using var chave = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var pedido = new CertificateRequest($"CN={nomes[0]}, O=Econcenter", chave, HashAlgorithmName.SHA256);
        var san = new SubjectAlternativeNameBuilder();
        foreach (var n in nomes) san.AddDnsName(n);
        pedido.CertificateExtensions.Add(san.Build());
        pedido.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        pedido.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        pedido.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        pedido.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(ca, true, false));
        using var servidor = pedido.Create(ca, agora.AddDays(-1), agora.AddYears(10), RandomNumberGenerator.GetBytes(16));
        return new(ca.ExportCertificatePem(), servidor.ExportCertificatePem(), chave.ExportPkcs8PrivateKeyPem());
    }

    /// <summary>
    /// pg_hba: no topo, recusa conexão SEM TLS dos papéis do app e da cópia (hostnossl … reject); cada regra existente
    /// do app ganha uma igual para a cópia (mesmo banco, mesma rede). Idempotente (linhas marcadas).
    /// </summary>
    public static string ExigirTlsNoHba(string hba)
    {
        var linhas = hba.Replace("\r\n", "\n").Split('\n').Where(l => !l.Contains(Marca, StringComparison.Ordinal)).ToList();
        var copias = new List<(int Depois, string Linha)>();
        for (var i = 0; i < linhas.Count; i++)
        {
            var m = RegraHost().Match(linhas[i]);
            if (m.Success && m.Groups["usuario"].Value == "econcenter_app")
                copias.Add((i, linhas[i][..m.Groups["usuario"].Index] + "econcenter_copia" + linhas[i][(m.Groups["usuario"].Index + "econcenter_app".Length)..] + "   " + Marca));
        }
        for (var k = copias.Count - 1; k >= 0; k--) linhas.Insert(copias[k].Depois + 1, copias[k].Linha);
        var topo = PapeisSoComTls.SelectMany(p => new[]
        {
            $"hostnossl all {p,-16} 0.0.0.0/0  reject   {Marca}",
            $"hostnossl all {p,-16} ::/0       reject   {Marca}",
        }).ToList();
        var primeira = linhas.FindIndex(l => Regex.IsMatch(l, @"^\s*(host|hostssl|hostnossl|hostgssenc|hostnogssenc)\s"));
        linhas.InsertRange(primeira < 0 ? linhas.Count : primeira, topo);
        return string.Join("\n", linhas);
    }

    [GeneratedRegex(@"^\s*host(ssl)?\s+\S+\s+(?<usuario>\S+)\s")]
    private static partial Regex RegraHost();

    /// <summary>
    /// Liga o TLS no PostgreSQL desta máquina (conexão de superusuário) e devolve o certificado da autoridade.
    /// Se já está ligado e <paramref name="autoridadeAtual"/> existe, não gera de novo (os computadores continuam valendo).
    /// Grava server.crt/server.key pelo próprio PostgreSQL (dono certo). No Linux a chave precisa de chmod 600 depois
    /// (o servidor da clínica é Windows, onde o PostgreSQL não confere permissão do arquivo).
    /// </summary>
    public static async Task<(string AutoridadePem, bool Gerou, string Detalhe)> AplicarAsync(
        NpgsqlConnection conSuper, IEnumerable<string> nomesDoServidor, string? autoridadeAtual,
        Func<string, Task>? conferirConexaoCifrada = null, CancellationToken ct = default)
    {
        var dados = await MostrarAsync(conSuper, "data_directory", ct);
        var hbaArquivo = await MostrarAsync(conSuper, "hba_file", ct);
        var temChave = await EscalarAsync<bool>(conSuper,
            "SELECT (pg_stat_file('server.crt', true)).size IS NOT NULL AND (pg_stat_file('server.key', true)).size IS NOT NULL", ct);
        string autoridade;
        var gerou = false;
        if (temChave && !string.IsNullOrWhiteSpace(autoridadeAtual) && await SslLigadoAsync(conSuper, ct))
        {
            autoridade = autoridadeAtual;
        }
        else
        {
            var c = Gerar(nomesDoServidor);
            await GravarNoServidorAsync(conSuper, Path.Combine(dados, "server.crt"), c.ServidorPem, ct);
            await GravarNoServidorAsync(conSuper, Path.Combine(dados, "server.key"), c.ChavePem, ct);
            autoridade = c.AutoridadePem;
            gerou = true;
        }
        foreach (var sql in new[]
                 {
                     "ALTER SYSTEM SET ssl = 'on'", "ALTER SYSTEM SET ssl_cert_file = 'server.crt'",
                     "ALTER SYSTEM SET ssl_key_file = 'server.key'", "ALTER SYSTEM SET ssl_min_protocol_version = 'TLSv1.2'",
                 })
            await using (var cmd = new NpgsqlCommand(sql, conSuper)) await cmd.ExecuteNonQueryAsync(ct);

        // lido e gravado pelo próprio PostgreSQL: não precisa abrir o Implantador como administrador do Windows
        var hbaAntes = await LerDoServidorAsync(conSuper, hbaArquivo, ct);
        var hbaNovo = ExigirTlsNoHba(hbaAntes);
        if (hbaNovo != hbaAntes.Replace("\r\n", "\n"))
        {
            await GravarNoServidorAsync(conSuper, hbaArquivo + ".antes-tls", hbaAntes, ct);
            await GravarNoServidorAsync(conSuper, hbaArquivo, hbaNovo, ct);
        }
        await EscalarAsync<bool>(conSuper, "SELECT pg_reload_conf()", ct);

        // confere: pg_hba sem erro e SSL ligado; se o pg_hba ficou com erro, volta o anterior
        for (var i = 0; i < 20 && !await SslLigadoAsync(conSuper, ct); i++) await Task.Delay(250, ct);
        var errosHba = await EscalarAsync<long>(conSuper, "SELECT count(*) FROM pg_hba_file_rules WHERE error IS NOT NULL", ct);
        if (errosHba > 0)
        {
            await GravarNoServidorAsync(conSuper, hbaArquivo, hbaAntes, ct);
            await EscalarAsync<bool>(conSuper, "SELECT pg_reload_conf()", ct);
            throw new InvalidOperationException("O pg_hba.conf ficou com erro ao exigir TLS; voltei o arquivo anterior.");
        }
        if (!await SslLigadoAsync(conSuper, ct)) throw new InvalidOperationException("O PostgreSQL não ligou o SSL (confira o log do servidor).");
        // "ssl = on" não basta: se a chave for recusada o servidor só registra no log. Conecta de verdade com VerifyFull.
        if (conferirConexaoCifrada is not null) await conferirConexaoCifrada(autoridade);
        return (autoridade, gerou, gerou ? "certificado novo da clínica; TLS obrigatório para o app" : "TLS já ligado; certificado mantido");
    }

    private static async Task<bool> SslLigadoAsync(NpgsqlConnection con, CancellationToken ct) =>
        await EscalarAsync<string>(con, "SELECT setting FROM pg_settings WHERE name = 'ssl'", ct) == "on";

    private static async Task<string> MostrarAsync(NpgsqlConnection con, string parametro, CancellationToken ct) =>
        await EscalarAsync<string>(con, $"SELECT setting FROM pg_settings WHERE name = '{parametro}'", ct);   // nome fixo do código

    private static async Task<T> EscalarAsync<T>(NpgsqlConnection con, string sql, CancellationToken ct)
    {
        await using var c = new NpgsqlCommand(sql, con);
        return (T)(await c.ExecuteScalarAsync(ct))!;
    }

    private static async Task<string> LerDoServidorAsync(NpgsqlConnection con, string caminho, CancellationToken ct)
    {
        await using var c = new NpgsqlCommand("SELECT pg_read_file(@c)", con);
        c.Parameters.AddWithValue("c", caminho);
        return (string)(await c.ExecuteScalarAsync(ct))!;
    }

    /// <summary>Texto num arquivo do servidor, escrito pelo próprio PostgreSQL (COPY … TO, só superusuário).</summary>
    private static async Task GravarNoServidorAsync(NpgsqlConnection con, string caminho, string texto, CancellationToken ct)
    {
        await using (var c = new NpgsqlCommand("CREATE TEMP TABLE IF NOT EXISTS econ_tls_linhas (n integer, linha text); TRUNCATE econ_tls_linhas", con))
            await c.ExecuteNonQueryAsync(ct);
        var linhas = texto.Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
        await using (var c = new NpgsqlCommand("INSERT INTO econ_tls_linhas SELECT n, nullif(l, '') FROM unnest(@l::text[]) WITH ORDINALITY x(l, n)", con))
        {
            c.Parameters.AddWithValue("l", linhas);
            await c.ExecuteNonQueryAsync(ct);
        }
        // CSV com separador e aspas que não aparecem em PEM: cada linha sai igual, sem aspas nem escapes
        await using (var c = new NpgsqlCommand(
            $"COPY (SELECT linha FROM econ_tls_linhas ORDER BY n) TO {Migrador.LiteralSql(caminho)} WITH (FORMAT csv, DELIMITER E'\\x1f', QUOTE E'\\x1e')", con))
            await c.ExecuteNonQueryAsync(ct);
    }
}
