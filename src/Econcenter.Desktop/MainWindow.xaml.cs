using System.ComponentModel;
using System.Windows;
using Econcenter.Core.Configuracao;
using Econcenter.Desktop.Servicos;
using Microsoft.AspNetCore.Components.WebView;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Web.WebView2.Core;

namespace Econcenter.Desktop;

public partial class MainWindow : Window
{
    private readonly ServiceProvider _sp;

    public MainWindow()
    {
        var sc = new ServiceCollection();
        sc.AddWpfBlazorWebView();
#if DEBUG
        sc.AddBlazorWebViewDeveloperTools();
#endif
        sc.AddSingleton<ICifradorLocal, CifradorDpapi>();
        sc.AddSingleton<Sessao>();
        sc.AddSingleton<MarcaClinica>();
        sc.AddSingleton<TempoReal>();
        sc.AddSingleton<Carteiro>();
        sc.AddSingleton<Guardiao>();
        sc.AddSingleton<PonteCelular>();   // celular da Dra. (Parte 10)
        sc.AddSingleton<MarinaPonte>();   // JS da Marina → MarinaRepositorio (Parte 03)
        _sp = sc.BuildServiceProvider();
        Resources.Add("services", _sp);
        InitializeComponent();
        Web.BlazorWebViewInitialized += AoIniciarWebView;
    }

    /// <summary>Endereços do próprio app dentro do WebView2 (0.0.0.1 a partir do .NET 8; 0.0.0.0 antes).</summary>
    private static readonly string[] OrigensDoApp = ["https://0.0.0.1", "https://0.0.0.0", "http://0.0.0.1", "http://0.0.0.0"];

    private void AoIniciarWebView(object? sender, BlazorWebViewInitializedEventArgs e) =>
        e.WebView.CoreWebView2.PermissionRequested += AoPedirPermissao;

    /// <summary>
    /// Microfone da Marina: liberado só para as telas do próprio app (sem perguntar toda vez). Qualquer outra origem que
    /// peça o microfone é recusada; as outras permissões seguem o padrão do WebView2.
    /// </summary>
    private static void AoPedirPermissao(object? sender, CoreWebView2PermissionRequestedEventArgs e)
    {
        if (e.PermissionKind != CoreWebView2PermissionKind.Microphone) return;
        var origem = Uri.TryCreate(e.Uri, UriKind.Absolute, out var u) ? u.GetLeftPart(UriPartial.Authority) : "";
        e.State = OrigensDoApp.Contains(origem, StringComparer.OrdinalIgnoreCase) ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
    }

    /// <summary>Sair = fechar no X do Windows (sem logout por inatividade). Encerra a sessão no banco.</summary>
    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        try { await _sp.GetRequiredService<TempoReal>().DisposeAsync(); } catch { /* fechando mesmo assim */ }
        try { await _sp.GetRequiredService<Carteiro>().DisposeAsync(); } catch { /* fechando mesmo assim */ }
        try { await _sp.GetRequiredService<Guardiao>().DisposeAsync(); } catch { /* fechando mesmo assim */ }
        try { await _sp.GetRequiredService<PonteCelular>().DisposeAsync(); } catch { /* fechando mesmo assim */ }
        try { await _sp.GetRequiredService<Sessao>().EncerrarAsync(); } catch { /* fechando mesmo assim */ }
        try { _sp.GetRequiredService<MarinaPonte>().Dispose(); } catch { /* fechando mesmo assim */ }
    }
}
