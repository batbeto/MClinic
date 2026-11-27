using System.Text.RegularExpressions;

namespace Econcenter.Dados.Implantacao;

/// <summary>
/// Ajustes de texto no postgresql.conf e no pg_hba.conf para os outros computadores da clínica conectarem:
/// escutar na rede e aceitar o usuário do app só da rede local (samenet), com senha scram-sha-256.
/// Idempotente: rodar de novo não duplica linhas. Linhas da clínica ficam marcadas com "# econcenter".
/// </summary>
public static partial class ConfigPostgres
{
    public const string Marca = "# econcenter";

    [GeneratedRegex(@"^\s*#?\s*listen_addresses\s*=.*$", RegexOptions.Multiline)]
    private static partial Regex Listen();

    /// <summary>listen_addresses = '*' (o firewall do Windows limita à rede privada).</summary>
    public static string EscutarNaRede(string conf)
    {
        const string linha = "listen_addresses = '*'\t\t" + Marca;
        return Listen().IsMatch(conf) ? Listen().Replace(conf, linha, 1) : conf.TrimEnd() + Environment.NewLine + linha + Environment.NewLine;
    }

    /// <summary>
    /// Libera só o usuário do app, só no banco da clínica e só da rede local (samenet), com scram-sha-256.
    /// Fica antes das outras regras host para valer primeiro.
    /// </summary>
    public static string LiberarRedeLocal(string hba, string banco, string usuario = "econcenter_app")
    {
        var regra = $"host    {banco,-14} {usuario,-16} samenet                 scram-sha-256   {Marca}";
        var linhas = hba.Replace("\r\n", "\n").Split('\n').Where(l => !(l.Contains(Marca, StringComparison.Ordinal) && l.Contains($" {banco} ", StringComparison.Ordinal))).ToList();
        var primeiraHost = linhas.FindIndex(l => Regex.IsMatch(l, @"^\s*host(ssl|nossl)?\s"));
        if (primeiraHost < 0) linhas.Add(regra); else linhas.Insert(primeiraHost, regra);
        return string.Join(Environment.NewLine, linhas);
    }

    /// <summary>Já está liberado? (para o assistente mostrar "nada a fazer")</summary>
    public static bool RedeLocalLiberada(string hba, string banco) =>
        hba.Split('\n').Any(l => l.Contains(Marca, StringComparison.Ordinal) && l.Contains($" {banco} ", StringComparison.Ordinal) && !l.TrimStart().StartsWith('#'));
}
