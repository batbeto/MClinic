using System.IO;
using System.Net.Http;
using Econcenter.Core.Voz;
using Path = System.IO.Path;

namespace Econcenter.Desktop.Servicos;

/// <summary>
/// A voz da Marina, a Dora (Parte 08): baixa uma vez (em segundo plano, depois do login) o modelo e o motor para a pasta do
/// usuário. O computador não fala: ele só guarda os arquivos e entrega ao celular da Dra. pelo Wi-Fi (ServidorWifi).
/// </summary>
public static class VozDora
{
    public static readonly string Pasta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Econcenter", "voz");
    private static Task<bool>? _baixando;

    /// <summary>Começa a baixar o que falta (uma vez por execução; erro de rede tenta de novo na próxima abertura).</summary>
    public static void Iniciar()
    {
        if (_baixando is not null || PacoteDora.Pronto(Pasta)) return;
        _baixando = Task.Run(async () =>
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(20) };
            try { return await PacoteDora.BaixarAsync(Pasta, http); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
        });
    }
}
