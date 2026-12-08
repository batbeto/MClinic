using System.Text;

namespace Biblioteca.Base.Configuracao;

/// <summary>
/// Lê e grava arquivos .ini simples ([Secao] / Chave=Valor; comentários com ; ou #).
/// Origem: Econcenter (IniParser do config.ini). Seções e chaves sem diferenciar maiúsculas.
/// </summary>
/// <example>
/// var ini = LeitorIni.LerArquivo(@"C:\ProgramData\MeuApp\config.ini");
/// var porta = ini.Inteiro("Servidor", "Porta", 5432);
/// </example>
public sealed class LeitorIni
{
    private readonly Dictionary<string, Dictionary<string, string>> _secoes;

    private LeitorIni(Dictionary<string, Dictionary<string, string>> secoes) => _secoes = secoes;

    public static LeitorIni LerArquivo(string caminho) =>
        File.Exists(caminho) ? Interpretar(File.ReadAllText(caminho, Encoding.UTF8))
                             : throw new FileNotFoundException("Arquivo de configuração ausente.", caminho);

    public static LeitorIni Interpretar(string conteudo)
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
                if (!r.TryGetValue(nome, out atual)) r[nome] = atual = new(StringComparer.OrdinalIgnoreCase);
                continue;
            }
            var i = linha.IndexOf('=');
            if (i <= 0 || atual is null) continue;
            atual[linha[..i].Trim()] = linha[(i + 1)..].Trim();
        }
        return new LeitorIni(r);
    }

    public IEnumerable<string> Secoes => _secoes.Keys;

    /// <summary>Valor ou o padrão (valor vazio conta como ausente).</summary>
    public string Texto(string secao, string chave, string padrao = "") =>
        _secoes.TryGetValue(secao, out var s) && s.TryGetValue(chave, out var v) && v.Length > 0 ? v : padrao;

    public int Inteiro(string secao, string chave, int padrao) =>
        int.TryParse(Texto(secao, chave), out var v) ? v : padrao;

    public bool Logico(string secao, string chave, bool padrao) =>
        Texto(secao, chave).ToLowerInvariant() switch
        {
            "1" or "sim" or "true" or "verdadeiro" or "ligado" => true,
            "0" or "nao" or "não" or "false" or "falso" or "desligado" => false,
            _ => padrao,
        };

    /// <summary>Muda um valor (cria seção/chave se preciso).</summary>
    public void Definir(string secao, string chave, string valor)
    {
        if (!_secoes.TryGetValue(secao, out var s)) _secoes[secao] = s = new(StringComparer.OrdinalIgnoreCase);
        s[chave] = valor;
    }

    public string Serializar()
    {
        var sb = new StringBuilder();
        foreach (var (secao, chaves) in _secoes)
        {
            sb.Append('[').Append(secao).AppendLine("]");
            foreach (var (k, v) in chaves) sb.Append(k).Append('=').AppendLine(v);
            sb.AppendLine();
        }
        return sb.ToString();
    }

    /// <summary>Grava de forma segura: escreve num temporário e troca (não corrompe se faltar luz).</summary>
    public void Gravar(string caminho)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(caminho))!);
        var tmp = caminho + ".tmp";
        File.WriteAllText(tmp, Serializar(), new UTF8Encoding(false));
        File.Move(tmp, caminho, overwrite: true);
    }
}
