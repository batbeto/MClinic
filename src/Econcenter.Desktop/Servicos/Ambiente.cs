namespace Econcenter.Desktop.Servicos;

/// <summary>Build de desenvolvimento (Debug) ou da clínica (Release). Usado para esconder telas de teste na clínica.</summary>
public static class Ambiente
{
#if DEBUG
    public static bool Desenvolvimento => true;
#else
    public static bool Desenvolvimento => false;
#endif
}
