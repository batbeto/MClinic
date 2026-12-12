using Econcenter.Dados;
using Econcenter.Dados.Celular;

namespace Econcenter.Desktop.Servicos;

/// <summary>
/// O celular da Dra. (Parte 10): enquanto o programa está aberto com alguém logado, atende os pedidos dos celulares
/// autorizados (PonteCelularLaco). Se mais de um computador estiver aberto, só um atende por vez (trava no banco).
/// </summary>
public sealed class PonteCelular : IAsyncDisposable
{
    private PonteCelularLaco? _laco;

    public string Situacao => _laco?.Situacao ?? "Desligada";

    public void Iniciar(BancoEconcenter banco)
    {
        if (_laco is not null) return;
        _laco = new PonteCelularLaco(banco);
        _laco.Iniciar();
    }

    public async ValueTask DisposeAsync()
    {
        if (_laco is not null) await _laco.DisposeAsync();
        _laco = null;
    }
}
