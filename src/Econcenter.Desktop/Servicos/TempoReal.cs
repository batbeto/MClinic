using Econcenter.Dados;

namespace Econcenter.Desktop.Servicos;

/// <summary>
/// Tempo real entre os computadores: escuta o canal econ_mudancas (NOTIFY dos triggers tg_95_notificar
/// e do pg_notify que o app faz ao salvar Exames) e avisa as telas abertas, que recarregam sozinhas.
/// Começa depois do login; reconecta sozinha se a rede cair.
/// </summary>
public sealed class TempoReal : IAsyncDisposable
{
    private EscutaMudancas? _escuta;

    public event Action<EscutaMudancas.Mudanca>? AoMudar;

    public void Iniciar(BancoEconcenter banco)
    {
        if (_escuta is not null) return;
        _escuta = banco.CriarEscuta();
        _escuta.AoMudar += m => AoMudar?.Invoke(m);
        _escuta.Iniciar();
    }

    public async ValueTask DisposeAsync()
    {
        if (_escuta is not null) await _escuta.DisposeAsync();
        _escuta = null;
    }
}
