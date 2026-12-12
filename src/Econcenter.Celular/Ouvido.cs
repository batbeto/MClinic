using System.Text.Json.Nodes;
using Android.Content;
using Android.Content.PM;
using Android.Media;
using Android.OS;
using Android.Speech;

namespace Econcenter.Celular;

/// <summary>
/// O microfone da Marina no app: o reconhecimento de voz do Android, entregue à página como SpeechRecognition (android.js).
/// Cada frase é uma rodada (o Android para sozinho no silêncio); a página liga de novo, como faz no Chrome.
/// Tudo na linha da tela (o SpeechRecognizer exige).
/// </summary>
internal sealed class Ouvido(MainActivity a) : Java.Lang.Object, IRecognitionListener
{
    private SpeechRecognizer? _sr;
    private bool _ouvindo, _mudo;
    private long _ultimoNivel;
    private readonly Handler _h = new(Looper.MainLooper!);

    public string Iniciar(string lang, bool parcial, bool semBip)
    {
        if (a.CheckSelfPermission(Android.Manifest.Permission.RecordAudio) != Permission.Granted)
        {
            a.RequestPermissions([Android.Manifest.Permission.RecordAudio], 8);
            return """{"erro":"not-allowed"}""";
        }
        if (!SpeechRecognizer.IsRecognitionAvailable(a)) return """{"erro":"service-not-allowed"}""";
        _sr ??= SpeechRecognizer.CreateSpeechRecognizer(a);
        _sr!.SetRecognitionListener(this);
        if (_ouvindo) _sr.Cancel();
        var i = new Intent(RecognizerIntent.ActionRecognizeSpeech);
        i.PutExtra(RecognizerIntent.ExtraLanguageModel, RecognizerIntent.LanguageModelFreeForm);
        i.PutExtra(RecognizerIntent.ExtraLanguage, string.IsNullOrEmpty(lang) ? "pt-BR" : lang);
        i.PutExtra(RecognizerIntent.ExtraPartialResults, parcial);
        i.PutExtra(RecognizerIntent.ExtraMaxResults, 1);
        i.PutExtra(RecognizerIntent.ExtraCallingPackage, a.PackageName);
        // o Android toca um "bip" a cada rodada; com a Marina calada, o app tira o som só nesse instante
        if (semBip) Mudo(true);
        _ouvindo = true;
        _sr.StartListening(i);
        return "{}";
    }

    public void Parar() { if (_ouvindo) _sr?.StopListening(); }

    /// <summary>Cancela a rodada. avisar: a página recebe o fim (ex.: o app foi para segundo plano).</summary>
    public void Cancelar(bool avisar)
    {
        var estava = _ouvindo;
        _ouvindo = false;
        _sr?.Cancel();
        Mudo(false);
        if (avisar && estava) Fim("aborted");
    }

    public void Fechar() { Cancelar(false); _sr?.Destroy(); _sr = null; }

    private void Mudo(bool sim)
    {
        if (_mudo == sim) return;
        _mudo = sim;
        try
        {
            var am = (AudioManager?)a.GetSystemService(Context.AudioService);
            am?.AdjustStreamVolume(Android.Media.Stream.Music, sim ? Adjust.Mute : Adjust.Unmute, 0);
        }
        catch (Java.Lang.SecurityException) { }
        if (sim) _h.PostDelayed(() => Mudo(false), 1500);   // nunca fica mudo por engano
    }

    private void Evento(string f, string? texto = null, string? erro = null)
    {
        var o = new JsonObject { ["e"] = "ouvir", ["f"] = f };
        if (texto is not null) o["t"] = texto;
        if (erro is not null) o["erro"] = erro;
        a.Avisar(o);
    }

    private void Fim(string? erro) => Evento("fim", erro: erro);

    private static string? Texto(Bundle? b) => b?.GetStringArrayList(SpeechRecognizer.ResultsRecognition)?.FirstOrDefault();

    public void OnReadyForSpeech(Bundle? @params) { Mudo(false); Evento("inicio"); }
    public void OnBeginningOfSpeech() { }
    public void OnBufferReceived(byte[]? buffer) { }
    public void OnEndOfSpeech() { }
    public void OnEvent(int eventType, Bundle? @params) { }

    public void OnRmsChanged(float rmsdB)
    {
        var agora = SystemClock.ElapsedRealtime();
        if (agora - _ultimoNivel < 90) return;
        _ultimoNivel = agora;
        a.Avisar(new JsonObject { ["e"] = "nivel", ["v"] = Math.Clamp((rmsdB + 2f) / 12f, 0f, 1f) });
    }

    public void OnPartialResults(Bundle? partialResults)
    {
        if (_ouvindo && Texto(partialResults) is { Length: > 0 } t) Evento("parcial", t);
    }

    public void OnResults(Bundle? results)
    {
        if (!_ouvindo) return;
        _ouvindo = false;
        Mudo(false);
        if (Texto(results) is { Length: > 0 } t) Evento("final", t);
        Fim(null);
    }

    public void OnError(SpeechRecognizerError error)
    {
        if (!_ouvindo) return;
        _ouvindo = false;
        Mudo(false);
        // os mesmos nomes de erro do Chrome, que o kit da Marina já entende
        Fim((int)error switch
        {
            3 => "audio-capture",
            5 or 8 => "aborted",
            6 or 7 => "no-speech",
            9 => "not-allowed",
            12 => "language-not-supported",
            _ => "network",   // 1, 2, 4, 10, 11, 13: rede ou serviço de voz
        });
    }
}
