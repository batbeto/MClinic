using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Biblioteca.Base.Configuracao;

namespace Biblioteca.Base.Seguranca;

/// <summary>
/// Cifra só para ESTE computador (DPAPI LocalMachine). Só Windows.
/// Use uma entropia própria por aplicativo, ex.: "MeuApp.config.ini.v1".
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class CifradorDpapi(string entropia) : ICifradorLocal
{
    private readonly byte[] _entropia = Encoding.UTF8.GetBytes(entropia);

    public string Cifrar(string textoPuro) => Convert.ToBase64String(
        ProtectedData.Protect(Encoding.UTF8.GetBytes(textoPuro), _entropia, DataProtectionScope.LocalMachine));

    public string Decifrar(string cifradoBase64) => Encoding.UTF8.GetString(
        ProtectedData.Unprotect(Convert.FromBase64String(cifradoBase64), _entropia, DataProtectionScope.LocalMachine));
}
