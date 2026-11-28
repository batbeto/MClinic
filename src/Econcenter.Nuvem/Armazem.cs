using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Econcenter.Nuvem;

/// <summary>Resultado publicado pela clínica: só o hash do token e do código; os PDFs ficam numa pasta própria.</summary>
public sealed class Resultado
{
    public string TokenHash { get; set; } = "";
    public string CodigoHash { get; set; } = "";
    public DateTime Expira { get; set; }
    public string Paciente { get; set; } = "";
    public string Titulo { get; set; } = "";
    public string Clinica { get; set; } = "";
    public string? Cidade { get; set; }
    public DateTime PublicadoEm { get; set; }
    public List<string> Arquivos { get; set; } = [];
    public int Tentativas { get; set; }
    public DateTime? BloqueadoAte { get; set; }
    public int Acessos { get; set; }
    public bool Revogado { get; set; }

    public bool Valido(DateTime agora) => !Revogado && Expira > agora;
}

/// <summary>
/// Guarda em disco (pasta "dados"): eventos do WhatsApp (eventos.jsonl, com número sequencial) e resultados
/// publicados (resultados/{hash}/). Sem banco de dados na nuvem: o banco da clínica continua só na clínica.
/// Eventos com mais de 30 dias e resultados vencidos há mais de 7 dias são apagados da nuvem.
/// </summary>
public sealed class Armazem
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly string _pasta;
    private readonly object _trava = new();
    private long _seq;

    public Armazem(string pasta)
    {
        _pasta = pasta;
        Directory.CreateDirectory(Path.Combine(_pasta, "resultados"));
        _seq = LerEventos().Select(e => e.Seq).DefaultIfEmpty(0).Max();
    }

    private string ArquivoEventos => Path.Combine(_pasta, "eventos.jsonl");

    public static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).ToLowerInvariant();

    // ------------------------------------------------------------------ eventos

    public void Guardar(IEnumerable<Evento> eventos)
    {
        lock (_trava)
        {
            var linhas = eventos.Select(e => JsonSerializer.Serialize(e with { Seq = ++_seq }, Json)).ToList();
            if (linhas.Count > 0) File.AppendAllLines(ArquivoEventos, linhas);
        }
    }

    public List<Evento> Depois(long seq, int limite = 500)
    {
        lock (_trava) return LerEventos().Where(e => e.Seq > seq).OrderBy(e => e.Seq).Take(limite).ToList();
    }

    private List<Evento> LerEventos() =>
        File.Exists(ArquivoEventos)
            ? File.ReadLines(ArquivoEventos).Where(l => l.Length > 2).Select(l => JsonSerializer.Deserialize<Evento>(l, Json)!).ToList()
            : [];

    // ------------------------------------------------------------------ resultados

    private string PastaResultado(string tokenHash) => Path.Combine(_pasta, "resultados", tokenHash);

    public void Publicar(Resultado r, IReadOnlyList<(string Nome, byte[] Pdf)> arquivos)
    {
        var pasta = PastaResultado(r.TokenHash);
        lock (_trava)
        {
            if (Directory.Exists(pasta)) Directory.Delete(pasta, true);
            Directory.CreateDirectory(pasta);
            r.Arquivos.Clear();
            for (var i = 0; i < arquivos.Count; i++)
            {
                File.WriteAllBytes(Path.Combine(pasta, $"{i}.pdf"), arquivos[i].Pdf);
                r.Arquivos.Add(arquivos[i].Nome);
            }
            Salvar(r);
        }
    }

    public Resultado? Ler(string token)
    {
        var arq = Path.Combine(PastaResultado(Hash(token)), "resultado.json");
        lock (_trava) return File.Exists(arq) ? JsonSerializer.Deserialize<Resultado>(File.ReadAllText(arq), Json) : null;
    }

    public void Salvar(Resultado r)
    {
        lock (_trava) File.WriteAllText(Path.Combine(PastaResultado(r.TokenHash), "resultado.json"), JsonSerializer.Serialize(r, Json));
    }

    public byte[]? Pdf(Resultado r, int indice)
    {
        var arq = Path.Combine(PastaResultado(r.TokenHash), $"{indice}.pdf");
        return indice >= 0 && indice < r.Arquivos.Count && File.Exists(arq) ? File.ReadAllBytes(arq) : null;
    }

    /// <summary>Limpeza diária: tira da nuvem o que já não serve.</summary>
    public void Limpar(DateTime agora)
    {
        lock (_trava)
        {
            var manter = LerEventos().Where(e => e.Em > agora.AddDays(-30)).Select(e => JsonSerializer.Serialize(e, Json)).ToList();
            File.WriteAllLines(ArquivoEventos, manter);
            foreach (var d in Directory.GetDirectories(Path.Combine(_pasta, "resultados")))
            {
                var arq = Path.Combine(d, "resultado.json");
                if (!File.Exists(arq)) continue;
                var r = JsonSerializer.Deserialize<Resultado>(File.ReadAllText(arq), Json);
                if (r is null || r.Revogado || r.Expira < agora.AddDays(-7)) Directory.Delete(d, true);
            }
        }
    }
}
