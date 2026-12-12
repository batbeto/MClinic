using System.Text.Json;
using System.Text.Json.Nodes;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Net.Http;
using Android.OS;
using Android.Runtime;
using Android.Views;
using Android.Webkit;
using Econcenter.Core.Celular;
using Uri = Android.Net.Uri;

namespace Econcenter.Celular;

/// <summary>
/// O app do celular da Dra.: uma tela só, com a MESMA página do celular que os computadores da clínica servem (https://PC:8443/c).
///   • Confia só nos computadores da clínica: o QR code traz a impressão do certificado da clínica; o app baixa o certificado
///     do PC e guarda. Cada PC tem o seu certificado assinado por ele, e o app confere a assinatura (não precisa instalar nada no Android).
///   • Dá à página o microfone (SpeechRecognizer) e a voz (TextToSpeech) do Android, que o WebView não tem (android.js).
///   • Se o PC fechar, abre outro PC da clínica que esteja aberto (a página manda a lista).
/// </summary>
[Activity(Label = "Econcenter", MainLauncher = true, Icon = "@mipmap/icone", Theme = "@android:style/Theme.DeviceDefault.Light.NoActionBar",
    LaunchMode = LaunchMode.SingleTask, WindowSoftInputMode = SoftInput.AdjustResize,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize
                           | ConfigChanges.KeyboardHidden | ConfigChanges.Keyboard | ConfigChanges.UiMode)]
public class MainActivity : Activity
{
    /// <summary>Endereço das páginas do próprio app (leitor de QR, aviso de sem PC). Nunca sai do celular.</summary>
    internal const string Local = "https://app.econcenter/";
    internal const string MarcaNoNavegador = " EconcenterApp/1";

    internal WebView Web = null!;
    internal Guardado G = null!;
    private Ouvido _ouvido = null!;
    private Fala _fala = null!;
    private readonly HashSet<string> _confiaveis = [];   // origens dos PCs conferidas pelo certificado da clínica
    private readonly Queue<string> _fila = new();         // PCs para tentar agora
    private bool _erroNestaCarga, _naPaginaLocal;

    protected override void OnCreate(Bundle? estado)
    {
        base.OnCreate(estado);
        Window!.AddFlags(WindowManagerFlags.KeepScreenOn);   // não apaga enquanto a Doutora dita
        Window.SetStatusBarColor(Color.ParseColor("#0F3B3A"));
        G = new Guardado(GetSharedPreferences("econcenter", FileCreationMode.Private)!);
        Web = new WebView(this);
        var s = Web.Settings;
        s.JavaScriptEnabled = true;
        s.DomStorageEnabled = true;
        s.MediaPlaybackRequiresUserGesture = false;
        s.AllowFileAccess = false;
        s.AllowContentAccess = false;
        s.MixedContentMode = MixedContentHandling.NeverAllow;
        s.SetSupportMultipleWindows(false);
        s.JavaScriptCanOpenWindowsAutomatically = false;
        s.UserAgentString = (s.UserAgentString ?? "") + MarcaNoNavegador;
        Web.SetBackgroundColor(Color.ParseColor("#0F3B3A"));
        Web.SetWebViewClient(new Cliente(this));
        Web.SetWebChromeClient(new Cromo(this));
        SetContentView(Web);
        _ouvido = new Ouvido(this);
        _fala = new Fala(this);
        Arquivos.Limpar(this);
        PedirPermissoes();
        Abrir();
    }

    private void PedirPermissoes()
    {
        var faltam = new[] { Android.Manifest.Permission.RecordAudio, Android.Manifest.Permission.Camera }
            .Where(p => CheckSelfPermission(p) != Permission.Granted).ToArray();
        if (faltam.Length > 0) RequestPermissions(faltam, 7);
    }

    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        if (_naPaginaLocal && !G.Pareado) AbrirLeitor(null);   // a câmera acabou de ser liberada
    }

    // ------------------------------------------------------------------ abrir a Marina num PC da clínica
    internal void Abrir()
    {
        if (!G.Pareado) { AbrirLeitor(null); return; }
        _fila.Clear();
        foreach (var b in G.Enderecos()) _fila.Enqueue(b);
        ProximoPC();
    }

    private void ProximoPC()
    {
        if (_fila.Count == 0) { AbrirSemPC(); return; }
        _naPaginaLocal = false;
        Web.LoadUrl(G.Acesso!.EnderecoDaPagina(_fila.Dequeue()));
    }

    internal void AbrirLeitor(string? aviso)
    {
        _naPaginaLocal = true;
        var html = Ler("parear.html")
            .Replace("{{JSQR}}", Ler("jsQR.js"))
            .Replace("{{AVISO}}", aviso is null ? "null" : JsonValue.Create(aviso)!.ToJsonString())
            .Replace("{{PAREADO}}", G.Pareado ? "true" : "false");
        Web.LoadDataWithBaseURL(Local + "parear", html, "text/html", "utf-8", null);
    }

    private void AbrirSemPC()
    {
        _naPaginaLocal = true;
        const string html = """
            <!doctype html><html lang="pt-BR"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
            <style>html,body{margin:0;height:100%;background:#0F3B3A;color:#fff;font:16px/1.5 system-ui,sans-serif}
            main{padding:28px 20px;max-width:560px;margin:0 auto;display:flex;flex-direction:column;gap:14px}
            button{min-height:52px;border:0;border-radius:12px;font:700 16px system-ui,sans-serif;background:#5EEAD4;color:#0F3B3A}
            button.b2{background:transparent;color:#BFE3DF;border:1px solid #5EEAD4}</style></head><body><main>
            <h1 style="font-size:22px;margin:0">Nenhum computador da clínica respondeu</h1>
            <p style="margin:0;color:#DDF2EF">Confira se o celular está no <b>Wi-Fi da clínica</b> e se algum computador está com o Econcenter aberto.</p>
            <button onclick="prompt('econ-app:'+JSON.stringify({m:'tentarDeNovo',a:{}}),'')">Tentar de novo</button>
            <button class="b2" onclick="prompt('econ-app:'+JSON.stringify({m:'lerQr',a:{}}),'')">Ler outro QR code</button>
            </main></body></html>
            """;
        Web.LoadDataWithBaseURL(Local + "sem-pc", html, "text/html", "utf-8", null);
    }

    private string Ler(string asset)
    {
        using var s = Assets!.Open(asset);
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }

    // ------------------------------------------------------------------ página ↔ app
    internal static string Origem(string? url) =>
        url is not null && System.Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.GetLeftPart(UriPartial.Authority) : "";

    private bool PodeFalarComApp(string? url)
    {
        var o = Origem(url);
        return o == Origem(Local) || _confiaveis.Contains(o);
    }

    /// <summary>Chamada da página (prompt "econ-app:{m, a}"), na linha da tela. Devolve JSON para a página.</summary>
    internal string Tratar(string? url, string pedido)
    {
        if (!PodeFalarComApp(url)) return """{"erro":"origem"}""";
        string m; JsonElement a;
        try { using var d = JsonDocument.Parse(pedido); m = d.RootElement.GetProperty("m").GetString() ?? ""; a = d.RootElement.GetProperty("a").Clone(); }
        catch (JsonException) { return """{"erro":"pedido"}"""; }
        string Texto(string n) => a.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        float Numero(string n, float padrao) => a.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? (float)v.GetDouble() : padrao;
        bool Sim(string n) => a.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.True;
        var origemLocal = Origem(url) == Origem(Local);
        switch (m)
        {
            case "ouvir": return _ouvido.Iniciar(Texto("lang"), Sim("parcial"), Sim("semBip"));
            case "ouvirParar": _ouvido.Parar(); return "{}";
            case "ouvirCancelar": _ouvido.Cancelar(avisar: false); return "{}";
            case "falar": return _fala.Falar(Texto("id"), Texto("texto"), Numero("ritmo", 1), Numero("tom", 1));
            case "calar": _fala.Calar(); return "{}";
            case "abrirPdf": return Arquivos.AbrirPdf(this, Texto("nome"), Texto("dados"));
            case "lerQr": Web.Post(() => AbrirLeitor(null)); return "{}";
            case "tentarDeNovo": Web.Post(Abrir); return "{}";
            case "permissoes":
                StartActivity(new Intent(Android.Provider.Settings.ActionApplicationDetailsSettings, Uri.Parse("package:" + PackageName)));
                return "{}";
            case "parear" when origemLocal: return Parear(Texto("texto"));
            default: return """{"erro":"desconhecido"}""";
        }
    }

    /// <summary>Envia um aviso à página: window.__econAndroid({...}).</summary>
    internal void Avisar(JsonObject o) => RunOnUiThread(() =>
        Web.EvaluateJavascript("window.__econAndroid&&window.__econAndroid(" + o.ToJsonString() + ")", null));

    // ------------------------------------------------------------------ autorizar (QR code)
    private string Parear(string texto)
    {
        var l = Pareamento.Ler(texto);
        if (l is null) return """{"erro":"Este QR code não é o do Econcenter. No computador: Integrações → Celular da Dra. → Autorizar e mostrar o QR code."}""";
        _ = Task.Run(async () =>
        {
            try
            {
                byte[]? ca = null;
                if (l.EnderecoDoCertificado() is { } end)
                {
                    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
                    ca = await http.GetByteArrayAsync(end);
                    if (Pareamento.Impressao(ca) != l.ImpressaoCa)
                        throw new InvalidOperationException("O computador entregou um certificado diferente do QR code. Gere o QR code de novo.");
                }
                RunOnUiThread(() =>
                {
                    G.Salvar(l, ca);
                    _confiaveis.Clear();
                    Avisar(new JsonObject { ["e"] = "parear", ["ok"] = true });
                    Abrir();
                });
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException or IOException)
            {
                var msg = ex is InvalidOperationException ? ex.Message
                    : "Não consegui falar com o computador. Confira se o celular está no Wi-Fi da clínica e se o Econcenter está aberto.";
                Avisar(new JsonObject { ["e"] = "parear", ["ok"] = false, ["msg"] = msg });
            }
        });
        return """{"ok":true}""";
    }

    // ------------------------------------------------------------------ certificado dos PCs da clínica
    internal bool ConfiarNoPC(SslError erro)
    {
        if (G.CertificadoClinica is not { } caDer) return false;   // pela nuvem: só certificado público (o Android confere)
        try
        {
            var cert = erro.Certificate?.X509Certificate;
            if (cert is null) return false;
            var fabrica = Java.Security.Cert.CertificateFactory.GetInstance("X.509")!;
            using var mem = new MemoryStream(caDer);
            var ca = fabrica.GenerateCertificate(mem)!.JavaCast<Java.Security.Cert.X509Certificate>()!;
            cert.CheckValidity();
            cert.Verify(ca.PublicKey!);   // assinado pela autoridade da clínica (cada PC tem o seu, com o IP dele)
            _confiaveis.Add(Origem(erro.Url));
            return true;
        }
        catch (Java.Lang.Exception) { return false; }
    }

    // ------------------------------------------------------------------ ciclo da tela
    protected override void OnPause()
    {
        base.OnPause();
        _ouvido.Cancelar(avisar: true);   // em segundo plano o Android não deixa ouvir; a página liga de novo ao voltar
        _fala.Calar();
        Web.OnPause();
        Web.PauseTimers();
    }

    protected override void OnResume()
    {
        base.OnResume();
        Web.OnResume();
        Web.ResumeTimers();
    }

    protected override void OnDestroy()
    {
        _ouvido.Fechar();
        _fala.Fechar();
        base.OnDestroy();
    }

    public override void OnBackPressed()
    {
        if (_naPaginaLocal && G.Pareado) { Abrir(); return; }
        MoveTaskToBack(true);   // "voltar" na Marina só esconde o app (não fecha a conversa)
    }

    // ------------------------------------------------------------------ navegador por dentro
    private sealed class Cliente(MainActivity a) : WebViewClient
    {
        public override bool ShouldOverrideUrlLoading(WebView? view, IWebResourceRequest? request)
        {
            var url = request?.Url?.ToString() ?? "";
            if (url.StartsWith(Local, StringComparison.Ordinal)) return false;
            // dentro do app só a página do celular nos PCs da clínica (https://PC:8443/c); o resto abre fora
            if (System.Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == "https" && u.AbsolutePath.TrimEnd('/') == "/c") return false;
            try { a.StartActivity(new Intent(Intent.ActionView, request!.Url)); } catch (ActivityNotFoundException) { }
            return true;
        }

        public override void OnPageStarted(WebView? view, string? url, Bitmap? favicon)
        {
            base.OnPageStarted(view, url, favicon);
            a._erroNestaCarga = false;
            a._naPaginaLocal = url?.StartsWith(Local, StringComparison.Ordinal) == true;
        }

        public override void OnReceivedSslError(WebView? view, SslErrorHandler? handler, SslError? error)
        {
            if (error is not null && a.ConfiarNoPC(error)) { handler?.Proceed(); return; }
            handler?.Cancel();
            a._erroNestaCarga = true;
            // a página do celular num PC que não é da clínica (certificado de outro): tenta o próximo PC
            if (System.Uri.TryCreate(error?.Url, UriKind.Absolute, out var u) && u.AbsolutePath.TrimEnd('/') == "/c") a.Web.Post(a.ProximoPC);
        }

        public override void OnReceivedError(WebView? view, IWebResourceRequest? request, WebResourceError? error)
        {
            base.OnReceivedError(view, request, error);
            if (request?.IsForMainFrame != true) return;
            a._erroNestaCarga = true;
            a.Web.Post(a.ProximoPC);   // este PC está fechado ou fora da rede: tenta o próximo
        }

        public override void OnPageFinished(WebView? view, string? url)
        {
            base.OnPageFinished(view, url);
            if (a._erroNestaCarga || url is null || url.StartsWith(Local, StringComparison.Ordinal) || !url.StartsWith("https://", StringComparison.Ordinal)) return;
            if (a.G.CertificadoClinica is null) a._confiaveis.Add(Origem(url));   // pela nuvem: certificado público, conferido pelo Android
            if (!a._confiaveis.Contains(Origem(url))) return;
            a._fila.Clear();
            a.G.Atual = Origem(url);
            // a página guarda os PCs abertos agora; o app lembra para a próxima vez que abrir
            view?.EvaluateJavascript("localStorage.getItem('econ.celular.outros')", new Retorno(v => a.G.GuardarOutros(v)));
        }
    }

    private sealed class Cromo(MainActivity a) : WebChromeClient
    {
        public override bool OnJsPrompt(WebView? view, string? url, string? message, string? defaultValue, JsPromptResult? result)
        {
            if (message is null || !message.StartsWith("econ-app:", StringComparison.Ordinal)) return base.OnJsPrompt(view, url, message, defaultValue, result);
            string resposta;
            try { resposta = a.Tratar(url ?? view?.Url, message["econ-app:".Length..]); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { resposta = """{"erro":"app"}"""; }
            result?.Confirm(resposta);
            return true;
        }

        public override void OnPermissionRequest(PermissionRequest? request)
        {
            if (request is null) return;
            // só o leitor de QR do próprio app usa a câmera; o microfone é do Android (Ouvido), nunca do navegador
            var pedidos = request.GetResources() ?? [];
            if (Origem(request.Origin?.ToString()) == Origem(Local) && pedidos.Contains(PermissionRequest.ResourceVideoCapture)
                && a.CheckSelfPermission(Android.Manifest.Permission.Camera) == Permission.Granted)
                request.Grant([PermissionRequest.ResourceVideoCapture]);
            else request.Deny();
        }
    }

    private sealed class Retorno(Action<string?> f) : Java.Lang.Object, IValueCallback
    {
        public void OnReceiveValue(Java.Lang.Object? value) => f(value?.ToString());
    }
}
