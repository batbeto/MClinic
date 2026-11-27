using System.ComponentModel;
using System.Windows;
using Econcenter.Core.Configuracao;
using Econcenter.Desktop.Servicos;
using Microsoft.Extensions.DependencyInjection;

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
        _sp = sc.BuildServiceProvider();
        Resources.Add("services", _sp);
        InitializeComponent();
    }

    /// <summary>Sair = fechar no X do Windows (sem logout por inatividade). Encerra a sessão no banco.</summary>
    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        try { await _sp.GetRequiredService<TempoReal>().DisposeAsync(); } catch { /* fechando mesmo assim */ }
        try { await _sp.GetRequiredService<Carteiro>().DisposeAsync(); } catch { /* fechando mesmo assim */ }
        try { await _sp.GetRequiredService<Guardiao>().DisposeAsync(); } catch { /* fechando mesmo assim */ }
        try { await _sp.GetRequiredService<Sessao>().EncerrarAsync(); } catch { /* fechando mesmo assim */ }
    }
}
