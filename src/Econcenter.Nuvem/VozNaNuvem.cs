using Econcenter.Core.Voz;

namespace Econcenter.Nuvem;

/// <summary>A voz da Dora para o celular (Parte 08): baixa o pacote uma vez e entrega os arquivos pequenos embutidos.</summary>
public static class VozNaNuvem
{
    private static Task? _baixando;
    private static readonly object Trava = new();
    private static readonly string[] Pequenos = ["ort-wasm-simd-threaded.mjs", "lexico.json", "pf_dora.bin"];

    public static void Baixar(string pasta)
    {
        lock (Trava)
        {
            if (_baixando is { IsCompleted: false }) return;
            _baixando = Task.Run(async () =>
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(20) };
                try { await PacoteDora.BaixarAsync(pasta, http); } catch (IOException) { }
            });
        }
    }

    public static byte[]? Pequeno(string nome)
    {
        if (!Pequenos.Contains(nome)) return null;
        using var s = typeof(VozNaNuvem).Assembly.GetManifestResourceStream("Celular.voz." + nome);
        if (s is null) return null;
        using var m = new MemoryStream();
        s.CopyTo(m);
        return m.ToArray();
    }
}
