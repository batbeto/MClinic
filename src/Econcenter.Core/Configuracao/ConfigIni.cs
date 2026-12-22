using System.Text;

namespace Econcenter.Core.Configuracao;

/// <summary>
/// Conteúdo do config.ini de cada computador.
/// Local padrão: C:\ProgramData\Econcenter\config.ini
///
/// [Servidor]
/// Nome=SERVIDOR          ← nome do PC (nunca o IP na tela)
/// Porta=5432
/// Banco=econcenter
/// Usuario=econcenter_app
/// Senha=dpapi:AQAAANCMnd8B...   (ou texto:abc na 1ª vez; o app cifra e regrava)
/// SSL=Preferir
///
/// [Estacao]
/// Nome=RECEPCAO-01
///
/// [Arquivos]
/// Pasta=\\SERVIDOR\Econcenter
///
/// [Tecnico]
/// SenhaHash=pbkdf2-sha256$...   ← senha técnica para corrigir a conexão com o banco fora do ar
/// </summary>
public sealed record ConfigIni
{
    public const string CaminhoPadrao = @"C:\ProgramData\Econcenter\config.ini";
    public const string PrefixoCifrado = "dpapi:";
    public const string PrefixoTexto = "texto:";

    public string ServidorNome { get; init; } = "SERVIDOR";
    public int Porta { get; init; } = 5432;
    public string Banco { get; init; } = "econcenter";
    public string Usuario { get; init; } = "econcenter_app";
    /// <summary>Valor como está no arquivo (com prefixo dpapi: ou texto:).</summary>
    public string SenhaArmazenada { get; init; } = "";
    /// <summary>Legado (V022): a conexão é SEMPRE cifrada e confere o certificado do servidor (VerifyFull).</summary>
    public string Ssl { get; init; } = "VerificarCertificado";
    /// <summary>V022: certificado da autoridade da clínica (gerado pelo Implantador). Relativo = ao lado do config.ini.</summary>
    public string CertificadoServidor { get; init; } = ArquivoCertificadoPadrao;
    public const string ArquivoCertificadoPadrao = "servidor-ca.crt";
    /// <summary>Pasta do config.ini lido (para achar o certificado relativo).</summary>
    public string? Pasta { get; init; }

    /// <summary>Caminho absoluto do certificado da clínica.</summary>
    public string CaminhoCertificado() => Path.IsPathRooted(CertificadoServidor)
        ? CertificadoServidor
        : Path.Combine(Pasta ?? Path.GetDirectoryName(CaminhoPadrao)!, CertificadoServidor);
    public string EstacaoNome { get; init; } = Environment.MachineName;
    public string PastaArquivos { get; init; } = @"\\SERVIDOR\Econcenter";
    public string SenhaTecnicaHash { get; init; } = "";

    public bool SenhaPrecisaCifrar => SenhaArmazenada.StartsWith(PrefixoTexto, StringComparison.Ordinal);

    /// <summary>Lê o arquivo. Lança <see cref="ConfigIniException"/> com ERRO-CFG-01 se faltar.</summary>
    public static ConfigIni Ler(string caminho = CaminhoPadrao)
    {
        if (!File.Exists(caminho))
            throw new ConfigIniException(ErrosConexaoCodigos.ConfigAusente, $"{caminho} ausente");
        return Interpretar(File.ReadAllText(caminho, Encoding.UTF8)) with { Pasta = Path.GetDirectoryName(Path.GetFullPath(caminho)) };
    }

    public static ConfigIni Interpretar(string conteudo)
    {
        var secoes = IniParser.Ler(conteudo);
        string V(string secao, string chave, string padrao) =>
            secoes.TryGetValue(secao, out var s) && s.TryGetValue(chave, out var v) && v.Length > 0 ? v : padrao;

        var porta = int.TryParse(V("Servidor", "Porta", "5432"), out var p) && p is > 0 and < 65536
            ? p
            : throw new ConfigIniException(ErrosConexaoCodigos.ConfigInvalido, "Porta inválida no config.ini");

        return new ConfigIni
        {
            ServidorNome = V("Servidor", "Nome", "SERVIDOR"),
            Porta = porta,
            Banco = V("Servidor", "Banco", "econcenter"),
            Usuario = V("Servidor", "Usuario", "econcenter_app"),
            SenhaArmazenada = V("Servidor", "Senha", ""),
            Ssl = V("Servidor", "SSL", "VerificarCertificado"),
            CertificadoServidor = V("Servidor", "Certificado", ArquivoCertificadoPadrao),
            EstacaoNome = V("Estacao", "Nome", Environment.MachineName),
            PastaArquivos = V("Arquivos", "Pasta", $@"\\{V("Servidor", "Nome", "SERVIDOR")}\Econcenter"),
            SenhaTecnicaHash = V("Tecnico", "SenhaHash", ""),
        };
    }

    public string Gerar() =>
        $"""
        ; Econcenter — configuração deste computador
        ; Gerado em {DateTime.Now:dd/MM/yyyy HH:mm}. Não compartilhe este arquivo.

        [Servidor]
        Nome={ServidorNome}
        Porta={Porta}
        Banco={Banco}
        Usuario={Usuario}
        Senha={SenhaArmazenada}
        SSL=VerificarCertificado
        Certificado={CertificadoServidor}

        [Estacao]
        Nome={EstacaoNome}

        [Arquivos]
        Pasta={PastaArquivos}

        [Tecnico]
        SenhaHash={SenhaTecnicaHash}

        """;

    /// <summary>Grava de forma atômica (arquivo temporário + troca) para não corromper.</summary>
    public void Salvar(string caminho = CaminhoPadrao)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(caminho)!);
        var tmp = caminho + ".tmp";
        File.WriteAllText(tmp, Gerar(), new UTF8Encoding(false));
        File.Move(tmp, caminho, overwrite: true);
    }

    /// <summary>Senha do banco em texto, usando o cifrador da máquina.</summary>
    public string ObterSenha(ICifradorLocal cifrador)
    {
        if (SenhaArmazenada.StartsWith(PrefixoCifrado, StringComparison.Ordinal))
            return cifrador.Decifrar(SenhaArmazenada[PrefixoCifrado.Length..]);
        if (SenhaArmazenada.StartsWith(PrefixoTexto, StringComparison.Ordinal))
            return SenhaArmazenada[PrefixoTexto.Length..];
        return SenhaArmazenada;
    }

    /// <summary>Troca "texto:" por "dpapi:" (feito no primeiro uso em cada computador).</summary>
    public ConfigIni ComSenhaCifrada(ICifradorLocal cifrador) =>
        this with { SenhaArmazenada = PrefixoCifrado + cifrador.Cifrar(ObterSenha(cifrador)) };
}

/// <summary>Cifra segredos só para esta máquina (no Windows: DPAPI LocalMachine).</summary>
public interface ICifradorLocal
{
    string Cifrar(string textoPuro);
    string Decifrar(string cifradoBase64);
}

public sealed class ConfigIniException(string codigo, string detalhe) : Exception($"{codigo} · {detalhe}")
{
    public string Codigo { get; } = codigo;
    public string Detalhe { get; } = detalhe;
}

internal static class IniParser
{
    public static Dictionary<string, Dictionary<string, string>> Ler(string conteudo)
    {
        var r = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string>? atual = null;
        foreach (var bruta in conteudo.Split('\n'))
        {
            var linha = bruta.Trim().TrimStart('\uFEFF');
            if (linha.Length == 0 || linha[0] is ';' or '#') continue;
            if (linha[0] == '[' && linha[^1] == ']')
            {
                var nome = linha[1..^1].Trim();
                if (!r.TryGetValue(nome, out atual))
                    r[nome] = atual = new(StringComparer.OrdinalIgnoreCase);
                continue;
            }
            var i = linha.IndexOf('=');
            if (i <= 0 || atual is null) continue;
            atual[linha[..i].Trim()] = linha[(i + 1)..].Trim();
        }
        return r;
    }
}
