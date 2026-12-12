using System.IO;
using System.Net.Http;
using Econcenter.Core.Voz;
using Microsoft.JSInterop;
using Path = System.IO.Path;

namespace Econcenter.Desktop.Servicos;

/// <summary>
/// A voz da Marina, a Dora (Parte 08): baixa uma vez (em segundo plano, depois do login) o modelo e o motor para a pasta do
/// usuário e entrega ao JS da Marina (voz.js) quando ele pede. Sem os arquivos, a Marina usa a voz do Windows.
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

    /// <summary>O JS pede um arquivo grande (só os dois do pacote). Ainda baixando → null (a Marina tenta de novo depois).</summary>
    [JSInvokable("VozArquivo")]
    public static DotNetStreamReference? Arquivo(string nome)
    {
        if (PacoteDora.Grande(nome) is not { } a || !PacoteDora.Tem(Pasta, a)) return null;
        return new DotNetStreamReference(File.OpenRead(Path.Combine(Pasta, a.Nome)), leaveOpen: false);
    }
}
