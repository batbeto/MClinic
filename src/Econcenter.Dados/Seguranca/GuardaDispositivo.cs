using Econcenter.Core.Configuracao;

namespace Econcenter.Dados.Seguranca;

/// <summary>
/// V020 — onde este computador guarda a própria credencial (id no banco + segredo de 32 bytes).
/// O banco tem só o SHA-256 do segredo; sem o segredo, o código de uma sessão não liga conexão nenhuma.
/// </summary>
public interface IGuardaDispositivo
{
    (long Id, byte[] Segredo)? Ler();
    void Gravar(long id, byte[] segredo);
    void Esquecer();
}

/// <summary>Só na memória (testes e ferramentas): cada instância é um computador diferente.</summary>
public sealed class GuardaDispositivoMemoria : IGuardaDispositivo
{
    private (long Id, byte[] Segredo)? _valor;
    public (long Id, byte[] Segredo)? Ler() => _valor;
    public void Gravar(long id, byte[] segredo) => _valor = (id, segredo);
    public void Esquecer() => _valor = null;
}

/// <summary>
/// Arquivo ao lado do config.ini (C:\ProgramData\Econcenter\dispositivo.dat), com o segredo cifrado pelo mesmo
/// cifrador do config.ini (DPAPI da máquina). Formato: "v1;id;segredo-cifrado". Arquivo ilegível = computador novo.
/// </summary>
public sealed class GuardaDispositivoArquivo(string caminho, ICifradorLocal cifrador) : IGuardaDispositivo
{
    public (long Id, byte[] Segredo)? Ler()
    {
        try
        {
            if (!File.Exists(caminho)) return null;
            var p = File.ReadAllText(caminho).Trim().Split(';');
            if (p.Length != 3 || p[0] != "v1" || !long.TryParse(p[1], out var id)) return null;
            var segredo = Convert.FromBase64String(cifrador.Decifrar(p[2]));
            return segredo.Length == 32 ? (id, segredo) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException
                                   or System.Security.Cryptography.CryptographicException)
        {
            return null;
        }
    }

    public void Gravar(long id, byte[] segredo)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(caminho)!);
        var tmp = caminho + ".novo";
        File.WriteAllText(tmp, $"v1;{id};{cifrador.Cifrar(Convert.ToBase64String(segredo))}");
        File.Move(tmp, caminho, overwrite: true);
    }

    public void Esquecer()
    {
        // nada se apaga: o arquivo antigo fica marcado como substituído (útil para conferir depois)
        if (File.Exists(caminho)) File.Move(caminho, caminho + $".revogado-{DateTime.Now:yyyyMMddHHmmss}", overwrite: true);
    }
}
