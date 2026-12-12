using System.Text.Json.Nodes;
using Android.Speech.Tts;

namespace Econcenter.Celular;

/// <summary>
/// A voz do Android para a Marina enquanto a Dora (a voz dela, que vem do PC) ainda não chegou ao celular.
/// Entregue à página como speechSynthesis (android.js).
/// </summary>
internal sealed class Fala : Java.Lang.Object, TextToSpeech.IOnInitListener
{
    private readonly MainActivity _a;
    private readonly TextToSpeech _tts;
    private bool _pronta;

    public Fala(MainActivity a) { _a = a; _tts = new TextToSpeech(a, this); }

    public void OnInit(OperationResult status)
    {
        if (status != OperationResult.Success) return;
        _tts.SetLanguage(new Java.Util.Locale("pt", "BR"));
        _tts.SetOnUtteranceProgressListener(new Progresso(_a));
        _pronta = true;
    }

    public string Falar(string id, string texto, float ritmo, float tom)
    {
        if (!_pronta || string.IsNullOrEmpty(id)) return """{"erro":"sem-voz"}""";
        _tts.SetSpeechRate(Math.Clamp(ritmo, 0.5f, 2f));
        _tts.SetPitch(Math.Clamp(tom, 0.5f, 2f));
        return _tts.Speak(texto, QueueMode.Flush, null, id) == OperationResult.Success ? "{}" : """{"erro":"sem-voz"}""";
    }

    public void Calar() { if (_pronta) _tts.Stop(); }

    public void Fechar() { _tts.Stop(); _tts.Shutdown(); }

    private sealed class Progresso(MainActivity a) : UtteranceProgressListener
    {
        private void Evento(string? id, string f) { if (id is not null) a.Avisar(new JsonObject { ["e"] = "falar", ["id"] = id, ["f"] = f }); }
        public override void OnStart(string? utteranceId) => Evento(utteranceId, "inicio");
        public override void OnDone(string? utteranceId) => Evento(utteranceId, "fim");
        public override void OnError(string? utteranceId) => Evento(utteranceId, "erro");
        public override void OnStop(string? utteranceId, bool interrupted) => Evento(utteranceId, "fim");
    }
}
