using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Econcenter.Core.Dominio;

namespace Econcenter.Dados.Assinatura;

/// <summary>
/// Assina um PDF no padrão PAdES (ETSI.CAdES.detached) com uma atualização incremental: acrescenta o campo de assinatura,
/// reserva espaço para o CMS, calcula o ByteRange e o SHA-256 do que fica de fora do espaço reservado, pede o CMS a quem assina
/// (PSC em nuvem: VIDaaS / BirdID) e grava o CMS no espaço. O conteúdo original do PDF não é alterado.
/// Feito para os PDFs do QuestPDF (tabela xref clássica, sem formulário).
/// </summary>
public static partial class AssinadorPades
{
    /// <summary>Espaço para o CMS (assinatura + cadeia de certificados ICP-Brasil).</summary>
    public const int Espaco = 32 * 1024;

    /// <summary>Recebe os bytes assinados (fora do espaço reservado) e o SHA-256 deles; devolve o CMS (DER).</summary>
    public delegate Task<byte[]> FuncaoAssinar(byte[] dados, byte[] hashSha256, CancellationToken ct);

    private static readonly Encoding Latin1 = Encoding.Latin1;

    [GeneratedRegex(@"startxref\s+(\d+)\s+%%EOF\s*$")]
    private static partial Regex StartXref();

    public static async Task<byte[]> AssinarAsync(byte[] pdf, FuncaoAssinar assinar, string nome, string motivo, DateTime quando, CancellationToken ct = default)
    {
        var s = Latin1.GetString(pdf);
        var mx = StartXref().Match(s);
        if (!mx.Success) throw new RegraNegocioException("PDF em formato inesperado para assinar.");
        var prevXref = mx.Groups[1].Value;
        var trailer = Dicionario(s, s.IndexOf("<<", s.LastIndexOf("trailer", mx.Index, StringComparison.Ordinal), StringComparison.Ordinal));
        var tamanho = Numero(trailer, "Size");
        var raiz = Numero(trailer, "Root");
        var info = Regex.Match(trailer, @"/Info\s+(\d+)\s+0\s+R") is { Success: true } i ? i.Groups[1].Value : null;
        var id = Regex.Match(trailer, @"/ID\s*\[[^\]]*\]") is { Success: true } d ? d.Value : null;

        var catalogo = Objeto(s, raiz);
        if (catalogo.Contains("/AcroForm", StringComparison.Ordinal)) throw new RegraNegocioException("Este PDF já tem formulário ou assinatura.");
        var paginas = Objeto(s, Numero(catalogo, "Pages"));
        var primeira = int.Parse(Regex.Match(paginas, @"/Kids\s*\[\s*(\d+)\s+0\s+R").Groups[1].Value, CultureInfo.InvariantCulture);
        var pagina = Objeto(s, primeira);

        int sig = tamanho, campo = tamanho + 1, form = tamanho + 2;
        var novoCatalogo = catalogo[..^2] + $"\n/AcroForm {form} 0 R>>";
        var novaPagina = pagina.Contains("/Annots [", StringComparison.Ordinal)
            ? pagina.Replace("/Annots [", $"/Annots [{campo} 0 R ", StringComparison.Ordinal)
            : pagina[..^2] + $"\n/Annots [{campo} 0 R]>>";
        if (Regex.IsMatch(pagina, @"/Annots\s+\d+\s+0\s+R")) throw new RegraNegocioException("PDF com anotações em formato inesperado.");

        const string FaixaVazia = "/ByteRange [0 0000000000 0000000000 0000000000]";
        var espacoHex = "<" + new string('0', Espaco * 2) + ">";
        var fuso = quando.ToString("zzz", CultureInfo.InvariantCulture).Replace(":", "'") + "'";
        var objetos = new List<(int Num, string Texto)>
        {
            (sig, $"<</Type /Sig\n/Filter /Adobe.PPKLite\n/SubFilter /ETSI.CAdES.detached\n{FaixaVazia}\n/Contents {espacoHex}\n" +
                  $"/M (D:{quando:yyyyMMddHHmmss}{fuso})\n/Name {Texto(nome)}\n/Reason {Texto(motivo)}>>"),
            (campo, $"<</Type /Annot\n/Subtype /Widget\n/FT /Sig\n/T (Assinatura1)\n/V {sig} 0 R\n/F 132\n/Rect [0 0 0 0]\n/P {primeira} 0 R>>"),
            (form, $"<</Fields [{campo} 0 R]\n/SigFlags 3>>"),
            (raiz, novoCatalogo),
            (primeira, novaPagina),
        };

        var acrescimo = new StringBuilder();
        var inicio = pdf.Length;
        if (pdf[^1] != (byte)'\n') { acrescimo.Append('\n'); }
        var posicoes = new Dictionary<int, long>();
        foreach (var (num, texto) in objetos)
        {
            posicoes[num] = inicio + Latin1.GetByteCount(acrescimo.ToString());
            acrescimo.Append(num).Append(" 0 obj\n").Append(texto).Append("\nendobj\n");
        }
        var xref = inicio + Latin1.GetByteCount(acrescimo.ToString());
        acrescimo.Append("xref\n");
        foreach (var (num, pos) in posicoes.OrderBy(p => p.Key))
            acrescimo.Append(num).Append(" 1\n").Append(pos.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        acrescimo.Append($"trailer\n<</Size {tamanho + 3}\n/Root {raiz} 0 R{(info is null ? "" : $"\n/Info {info} 0 R")}{(id is null ? "" : "\n" + id)}\n/Prev {prevXref}>>\n");
        acrescimo.Append($"startxref\n{xref}\n%%EOF\n");

        var saida = new byte[pdf.Length + Latin1.GetByteCount(acrescimo.ToString())];
        pdf.CopyTo(saida, 0);
        Latin1.GetBytes(acrescimo.ToString(), 0, acrescimo.Length, saida, pdf.Length);

        // ByteRange: tudo menos o <...> do /Contents da assinatura
        var texto2 = Latin1.GetString(saida, pdf.Length, saida.Length - pdf.Length);
        var a = pdf.Length + texto2.IndexOf("/Contents <", StringComparison.Ordinal) + "/Contents ".Length;
        var b = a + espacoHex.Length;
        var faixa = $"/ByteRange [0 {a:D10} {b:D10} {saida.Length - b:D10}]";
        var posFaixa = pdf.Length + texto2.IndexOf(FaixaVazia, StringComparison.Ordinal);
        Latin1.GetBytes(faixa).CopyTo(saida, posFaixa);

        var dados = new byte[a + (saida.Length - b)];
        Buffer.BlockCopy(saida, 0, dados, 0, a);
        Buffer.BlockCopy(saida, b, dados, a, saida.Length - b);
        var cms = await assinar(dados, SHA256.HashData(dados), ct);
        if (cms.Length == 0 || cms.Length > Espaco) throw new RegraNegocioException("A assinatura devolvida não cabe no PDF.");
        Latin1.GetBytes(Convert.ToHexString(cms)).CopyTo(saida, a + 1);
        return saida;
    }

    /// <summary>Lê de volta o ByteRange e o CMS (conferência e testes).</summary>
    public static (byte[] Dados, byte[] Cms) Extrair(byte[] pdfAssinado)
    {
        var s = Latin1.GetString(pdfAssinado);
        var m = Regex.Matches(s, @"/ByteRange \[0 (\d+) (\d+) (\d+)\]").Last();
        int a = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), b = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        var dados = new byte[a + (pdfAssinado.Length - b)];
        Buffer.BlockCopy(pdfAssinado, 0, dados, 0, a);
        Buffer.BlockCopy(pdfAssinado, b, dados, a, pdfAssinado.Length - b);
        var bruto = Convert.FromHexString(s[(a + 1)..(b - 1)]);
        return (dados, bruto[..TamanhoDer(bruto)]);
    }

    /// <summary>Tamanho do CMS (SEQUENCE DER) dentro do espaço preenchido com zeros — não dá para só tirar os zeros do fim.</summary>
    private static int TamanhoDer(byte[] b)
    {
        if (b.Length < 2 || b[0] != 0x30) throw new RegraNegocioException("Assinatura em formato inesperado.");
        if (b[1] < 0x80) return 2 + b[1];
        var n = b[1] & 0x7F;
        var tam = 0;
        for (var i = 0; i < n; i++) tam = (tam << 8) | b[2 + i];
        return 2 + n + tam;
    }

    // ------------------------------------------------------------------ leitura mínima do PDF

    private static int Numero(string dicionario, string chave) =>
        Regex.Match(dicionario, $@"/{chave}\s+(\d+)") is { Success: true } m ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)
            : throw new RegraNegocioException($"PDF sem /{chave}.");

    /// <summary>Dicionário do objeto (a última versão, se houver atualizações).</summary>
    private static string Objeto(string s, int num)
    {
        var m = Regex.Matches(s, $@"(?<![0-9]){num}\s+0\s+obj\b");
        if (m.Count == 0) throw new RegraNegocioException($"PDF sem o objeto {num}.");
        return Dicionario(s, s.IndexOf("<<", m[^1].Index, StringComparison.Ordinal));
    }

    /// <summary>"&lt;&lt; … &gt;&gt;" equilibrado a partir da posição (pula strings e strings hexadecimais).</summary>
    private static string Dicionario(string s, int ini)
    {
        if (ini < 0) throw new RegraNegocioException("PDF em formato inesperado.");
        var nivel = 0;
        for (var i = ini; i < s.Length; i++)
        {
            var c = s[i];
            if (c == '(')
            {
                var prof = 0;
                for (; i < s.Length; i++)
                {
                    if (s[i] == '\\') { i++; continue; }
                    if (s[i] == '(') prof++;
                    else if (s[i] == ')' && --prof == 0) break;
                }
            }
            else if (c == '<' && i + 1 < s.Length && s[i + 1] == '<') { nivel++; i++; }
            else if (c == '<') { i = s.IndexOf('>', i); }
            else if (c == '>' && i + 1 < s.Length && s[i + 1] == '>')
            {
                nivel--;
                i++;
                if (nivel == 0) return s[ini..(i + 1)];
            }
        }
        throw new RegraNegocioException("PDF em formato inesperado.");
    }

    /// <summary>Texto PDF: hexadecimal em UTF-16BE (aceita acentos).</summary>
    private static string Texto(string t) => "<FEFF" + Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(t)) + ">";
}
