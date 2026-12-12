using System.Security.Cryptography;

namespace Econcenter.Core.Voz;

/// <summary>
/// A voz da Marina, a Dora (Parte 08): os dois arquivos grandes que o aparelho precisa para falar sem internet e sem
/// terceiros — o modelo Kokoro-82M (int8, Apache 2.0, voz pf_dora) e o motor onnxruntime-web (MIT). Baixados uma vez,
/// de endereços fixos, e só aceitos se o SHA-256 bater. O PC (Desktop) guarda na pasta do usuário; o serviço na nuvem
/// guarda na pasta dele e entrega ao celular. Os arquivos pequenos (léxico, voz pf_dora, glue JS) vão no próprio programa.
/// </summary>
public static class PacoteDora
{
    public sealed record Arquivo(string Nome, string[] Enderecos, string Sha256, long Tamanho);

    public static readonly Arquivo[] Grandes =
    [
        new("kokoro-v1.0.int8.onnx",
            ["https://github.com/thewh1teagle/kokoro-onnx/releases/download/model-files-v1.0/kokoro-v1.0.int8.onnx"],
            "6e742170d309016e5891a994e1ce1559c702a2ccd0075e67ef7157974f6406cb", 92_361_271),
        new("ort-wasm-simd-threaded.wasm",
            ["https://cdn.jsdelivr.net/npm/onnxruntime-web@1.31.1/dist/ort-wasm-simd-threaded.wasm",
             "https://unpkg.com/onnxruntime-web@1.31.1/dist/ort-wasm-simd-threaded.wasm"],
            "4b884c203b0fa48d057be3332c65513ff85aa3c5bddd6946acc0fab7ecda001d", 14_848_852),
    ];

    public static Arquivo? Grande(string nome) => Grandes.FirstOrDefault(a => a.Nome == nome);

    /// <summary>Já está na pasta (tamanho certo; o hash foi conferido ao baixar).</summary>
    public static bool Tem(string pasta, Arquivo a) => new FileInfo(Path.Combine(pasta, a.Nome)) is { Exists: true } f && f.Length == a.Tamanho;

    public static bool Pronto(string pasta) => Grandes.All(a => Tem(pasta, a));

    /// <summary>Baixa o que falta (um endereço depois do outro) e só guarda se o SHA-256 bater. Devolve se ficou pronto.</summary>
    public static async Task<bool> BaixarAsync(string pasta, HttpClient http, CancellationToken ct = default, IEnumerable<Arquivo>? arquivos = null)
    {
        Directory.CreateDirectory(pasta);
        foreach (var a in (arquivos ?? Grandes).Where(a => !Tem(pasta, a)))
        {
            var ok = false;
            foreach (var url in a.Enderecos)
            {
                var parte = Path.Combine(pasta, a.Nome + ".parte");
                try
                {
                    using (var resp = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct))
                    {
                        if (!resp.IsSuccessStatusCode) continue;
                        await using var origem = await resp.Content.ReadAsStreamAsync(ct);
                        await using var destino = File.Create(parte);
                        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                        var buf = new byte[1 << 16];
                        long total = 0;
                        int n;
                        while ((n = await origem.ReadAsync(buf, ct)) > 0)
                        {
                            total += n;
                            if (total > a.Tamanho) break;
                            hash.AppendData(buf, 0, n);
                            await destino.WriteAsync(buf.AsMemory(0, n), ct);
                        }
                        if (total != a.Tamanho || Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant() != a.Sha256) continue;
                    }
                    File.Move(parte, Path.Combine(pasta, a.Nome), overwrite: true);
                    ok = true;
                    break;
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException && !ct.IsCancellationRequested) { }
                finally { try { if (File.Exists(parte)) File.Delete(parte); } catch (IOException) { } }
            }
            if (!ok) return false;
        }
        return true;
    }
}
