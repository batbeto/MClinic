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
        _sp = sc.BuildServiceProvider();
        Resources.Add("services", _sp);
        InitializeComponent();
        Web.BlazorWebViewInitialized += AoIniciarWebView;
    }

    /// <summary>O programa do computador não usa microfone (a Marina fica no celular): qualquer pedido é recusado.</summary>
    private void AoIniciarWebView(object? sender, BlazorWebViewInitializedEventArgs e) =>
        e.WebView.CoreWebView2.PermissionRequested += (_, p) =>
        {
            if (p.PermissionKind == CoreWebView2PermissionKind.Microphone) p.State = CoreWebView2PermissionState.Deny;
        };

    /// <summary>Sair = fechar no X do Windows (sem logout por inatividade). Encerra a sessão no banco.</summary>
    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        try { await _sp.GetRequiredService<TempoReal>().DisposeAsync(); } catch { /* fechando mesmo assim */ }
        try { await _sp.GetRequiredService<Carteiro>().DisposeAsync(); } catch { /* fechando mesmo assim */ }
        try { await _sp.GetRequiredService<Guardiao>().DisposeAsync(); } catch { /* fechando mesmo assim */ }
        try { await _sp.GetRequiredService<PonteCelular>().DisposeAsync(); } catch { /* fechando mesmo assim */ }
        try { await _sp.GetRequiredService<Sessao>().EncerrarAsync(); } catch { /* fechando mesmo assim */ }
    }
}
