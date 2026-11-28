using Econcenter.Dados;
using Econcenter.Dados.WhatsApp;

namespace Econcenter.Desktop.Servicos;

/// <summary>
/// Roda o Mensageiro do WhatsApp a cada 30 segundos enquanto o programa está aberto com alguém logado:
/// cria as automáticas, envia a fila e busca na nuvem as respostas dos pacientes.
/// Erro de rede não derruba nada: tenta de novo no próximo ciclo.
/// </summary>
public sealed class Carteiro : IAsyncDisposable
{
    private CancellationTokenSource? _cts;
    private Task? _laco;
    private readonly SemaphoreSlim _uma = new(1, 1);

    /// <summary>Último resultado (o painel mostra problemas de envio).</summary>
    public ResumoCiclo? Ultimo { get; private set; }
    public DateTime? UltimoEm { get; private set; }

    public event Action? AoMudar;

    public void Iniciar(BancoEconcenter banco)
    {
        if (_laco is not null) return;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _laco = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
            using var t = new PeriodicTimer(TimeSpan.FromSeconds(30));
            do { await RodarAsync(banco, ct); }
            while (await t.WaitForNextTickAsync(ct));
        }, ct);
    }

    /// <summary>Roda um ciclo agora (ex.: "Atualizar" no painel).</summary>
    public async Task RodarAsync(BancoEconcenter banco, CancellationToken ct = default)
    {
        if (!await _uma.WaitAsync(0, ct)) return;
        try
        {
            Ultimo = await Mensageiro.CicloAsync(banco, DateTime.Now, ct: ct);
            UltimoEm = DateTime.Now;
            AoMudar?.Invoke();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (Sessao.EhFalhaConexao(ex) || ex is System.Net.Http.HttpRequestException or Core.Dominio.RegraNegocioException)
        {
            Ultimo = new ResumoCiclo(0, 0, 0, 0, ex is Core.Dominio.RegraNegocioException ? ex.Message : "Sem conexão: tenta de novo em 30 segundos.");
            UltimoEm = DateTime.Now;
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
