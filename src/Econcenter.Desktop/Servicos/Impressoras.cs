using System.IO;
using System.Printing;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Econcenter.Dados.Impressao;

namespace Econcenter.Desktop.Servicos;

/// <summary>Impressora que o Windows deste computador conhece (local ou da rede). <see cref="NaTela"/> nunca mostra IP.</summary>
public sealed record ImpressoraDisponivel(string Nome, string NaTela, bool Padrao);

/// <summary>
/// Impressão do laudo (Parte 06): lista as impressoras instaladas e manda as páginas A4 (as mesmas imagens da prévia, em
/// 300 dpi) para a fila do Windows. Devolve quando o Windows <b>aceitou</b> o trabalho — isso é "enviado", não "impresso".
/// </summary>
public static class Impressoras
{
    public static IReadOnlyList<ImpressoraDisponivel> Listar()
    {
        try
        {
            using var servidor = new LocalPrintServer();
            var padrao = LocalPrintServer.GetDefaultPrintQueue()?.FullName;
            return [.. servidor.GetPrintQueues([EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections])
                .Select(q => new ImpressoraDisponivel(q.FullName, EstadoImpressao.NomeParaMostrar(q.FullName), q.FullName == padrao))
                .OrderByDescending(x => x.Padrao).ThenBy(x => x.NaTela, StringComparer.CurrentCultureIgnoreCase)];
        }
        catch (Exception ex) when (ex is PrintSystemException or InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return [];
        }
    }

    /// <summary>Manda as páginas (PNG A4) para a impressora. Roda na thread da janela (WPF).</summary>
    public static Task ImprimirAsync(string impressora, IReadOnlyList<byte[]> paginas, string titulo) =>
        System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
        {
            using var servidor = new LocalPrintServer();
            var fila = servidor.GetPrintQueues([EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections])
                           .FirstOrDefault(q => q.FullName == impressora)
                       ?? throw new PrintSystemException("A impressora não está mais neste computador.");
            var a4 = new System.Windows.Size(96 * 8.27, 96 * 11.69);   // A4 em unidades do WPF (1/96 pol.)
            var doc = new FixedDocument();
            doc.DocumentPaginator.PageSize = a4;
            foreach (var png in paginas)
            {
                var img = new BitmapImage();
                img.BeginInit();
                img.StreamSource = new MemoryStream(png);
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.EndInit();
                img.Freeze();
                var pagina = new FixedPage { Width = a4.Width, Height = a4.Height };
                pagina.Children.Add(new Image { Source = img, Width = a4.Width, Height = a4.Height, Stretch = Stretch.Uniform });
                doc.Pages.Add(new PageContent { Child = pagina });
            }
            fila.CurrentJobSettings.Description = titulo;
            PrintQueue.CreateXpsDocumentWriter(fila).Write(doc);
        }).Task;
}
