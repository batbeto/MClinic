namespace Econcenter.Nuvem;

/// <summary>
/// A página do celular da Dra. (Parte 10): gerada por docs/marina/build_celular_app.py a partir do protótipo aprovado
/// (a mesma Marina do celular, com a cifra e o correio) e embutida aqui. Não tem dado nenhum: só o programa.
/// </summary>
public static class PaginaCelular
{
    public static readonly string Html = Ler();

    private static string Ler()
    {
        using var s = typeof(PaginaCelular).Assembly.GetManifestResourceStream("Celular.celular.html");
        if (s is null) return "<!doctype html><meta charset=utf-8><title>Marina</title><p>A página do celular não veio nesta versão do serviço.</p>";
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }
}
