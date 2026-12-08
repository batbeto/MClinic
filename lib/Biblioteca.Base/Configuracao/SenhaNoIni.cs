namespace Biblioteca.Base.Configuracao;

/// <summary>Cifra/decifra um texto só para esta máquina (ex.: DPAPI no Windows).</summary>
public interface ICifradorLocal
{
    string Cifrar(string textoPuro);
    string Decifrar(string cifrado);
}

/// <summary>
/// Senha guardada num .ini: na instalação vem como "texto:abc"; no primeiro uso o app cifra
/// e regrava como "dpapi:..." (nunca mais em texto puro). Origem: Econcenter (config.ini).
/// </summary>
public static class SenhaNoIni
{
    public const string PrefixoCifrado = "dpapi:";
    public const string PrefixoTexto = "texto:";

    public static bool PrecisaCifrar(string armazenado) => armazenado.StartsWith(PrefixoTexto, StringComparison.Ordinal);

    public static string Ler(string armazenado, ICifradorLocal cifrador)
    {
        if (armazenado.StartsWith(PrefixoCifrado, StringComparison.Ordinal)) return cifrador.Decifrar(armazenado[PrefixoCifrado.Length..]);
        if (armazenado.StartsWith(PrefixoTexto, StringComparison.Ordinal)) return armazenado[PrefixoTexto.Length..];
        return armazenado;
    }

    public static string Proteger(string senha, ICifradorLocal cifrador) => PrefixoCifrado + cifrador.Cifrar(senha);

    /// <summary>Se a senha está em texto, cifra e grava o .ini. Devolve true se regravou.</summary>
    public static bool CifrarSePreciso(LeitorIni ini, string secao, string chave, string caminho, ICifradorLocal cifrador)
    {
        var v = ini.Texto(secao, chave);
        if (!PrecisaCifrar(v)) return false;
        ini.Definir(secao, chave, Proteger(Ler(v, cifrador), cifrador));
        ini.Gravar(caminho);
        return true;
    }
}
