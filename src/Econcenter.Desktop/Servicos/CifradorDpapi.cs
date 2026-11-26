using System.Security.Cryptography;
using System.Text;
using Econcenter.Core.Configuracao;

namespace Econcenter.Desktop.Servicos;

/// <summary>Cifra a senha do banco no config.ini só para este computador (DPAPI LocalMachine).</summary>
public sealed class CifradorDpapi : ICifradorLocal
{
    private static readonly byte[] Entropia = "Econcenter.config.ini.v1"u8.ToArray();

    public string Cifrar(string textoPuro) => Convert.ToBase64String(
        ProtectedData.Protect(Encoding.UTF8.GetBytes(textoPuro), Entropia, DataProtectionScope.LocalMachine));

    public string Decifrar(string cifradoBase64) => Encoding.UTF8.GetString(
        ProtectedData.Unprotect(Convert.FromBase64String(cifradoBase64), Entropia, DataProtectionScope.LocalMachine));
}
