using System.IO;
using Econcenter.Dados;
using Econcenter.Dados.Backup;
using Econcenter.Dados.Drive;

namespace Econcenter.Desktop.Servicos;

/// <summary>
/// Faz as cópias de segurança no horário combinado. Só roda no computador escolhido em Integrações (o SERVIDOR),
/// enquanto o programa estiver aberto nele. Confere a cada 10 minutos se está na hora.
/// </summary>
public sealed class Guardiao : IAsyncDisposable
{
    private CancellationTokenSource? _cts;
    private Task? _laco;
    private readonly SemaphoreSlim _uma = new(1, 1);

    public void Iniciar(BancoEconcenter banco, string estacao, string pastaArquivos)
    {
        if (_laco is not null) return;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _laco = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromMinutes(1), ct);
            using var t = new PeriodicTimer(TimeSpan.FromMinutes(10));
            do
            {
                try
                {
                    var (c, _) = await CopiaSeguranca.ConfigAsync(banco, ct);
                    if (!string.Equals(c.Estacao, estacao, StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(c.Senha)) continue;
                    var ultima = await CopiaSeguranca.UltimaAsync(banco, ct);
                    if (CopiaSeguranca.NaHora(c, ultima.Em, DateTime.Now)) await FazerAgoraAsync(banco, c, pastaArquivos, ct);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) when (Sessao.EhFalhaConexao(ex) || ex is Core.Dominio.RegraNegocioException or IOException) { /* registrado; tenta no próximo */ }
            }
            while (await t.WaitForNextTickAsync(ct));
        }, ct);
    }

    /// <summary>"Fazer cópia agora" (Integrações) ou no horário. Envia ao Drive pela API se estiver ligado e conectado.</summary>
    public async Task<string> FazerAgoraAsync(BancoEconcenter banco, ConfigBackup c, string pastaArquivos, CancellationToken ct = default)
    {
        if (!await _uma.WaitAsync(0, ct)) throw new Core.Dominio.RegraNegocioException("Já tem uma cópia sendo feita agora.");
        try
        {
            var (drive, _) = await GoogleDrive.ConfigAsync(banco, ct);
            Func<string, CancellationToken, Task>? enviar = drive.Conectado
                ? async (arquivo, t) =>
                {
                    await using var f = File.OpenRead(arquivo);
                    await new GoogleDrive(drive).EnviarAsync(f, Path.GetFileName(arquivo), "application/octet-stream", ["Cópias do banco"], t);
                }
                : null;
            return await CopiaSeguranca.FazerAsync(banco, c, pastaArquivos, enviar, ct);
        }
        finally { _uma.Release(); }
    }

    public async ValueTask DisposeAsync()
    {
        if (_cts is null) return;
        await _cts.CancelAsync();
        try { if (_laco is not null) await _laco; } catch (OperationCanceledException) { }
        _cts.Dispose();
        (_cts, _laco) = (null, null);
    }
}
