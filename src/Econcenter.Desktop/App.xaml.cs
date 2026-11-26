using System.Windows;

namespace Econcenter.Desktop;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Erros inesperados: mostrar mensagem simples e registrar (nunca fechar sem aviso)
        DispatcherUnhandledException += (_, ex) =>
        {
            MessageBox.Show("Algo deu errado. Anote o que estava fazendo e avise o administrador.\n\n" + ex.Exception.Message,
                            "Sistema da clínica", MessageBoxButton.OK, MessageBoxImage.Warning);
            ex.Handled = true;
        };
    }
}
