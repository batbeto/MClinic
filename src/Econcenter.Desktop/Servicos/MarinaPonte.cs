using Econcenter.Core.Dominio;
using Econcenter.Dados.Marina;
using Microsoft.JSInterop;

namespace Econcenter.Desktop.Servicos;

/// <summary>
/// O objeto .NET que o JS da Marina (wwwroot/js/marina/ponte.js) chama por <see cref="DotNetObjectReference"/>.
/// Só repassa para o <see cref="PonteMarina"/> (Dados): o JS pede, o C# decide e grava (MarinaRepositorio).
/// Uma por janela (singleton). As telas usam <see cref="GarantirAsync"/> e <see cref="VincularAsync"/>.
/// </summary>
public sealed class MarinaPonte(Sessao sessao) : IDisposable
{
    private DotNetObjectReference<MarinaPonte>? _ref;

    /// <summary>Liga a ponte no WebView (pode chamar várias vezes). Depois disso o kit grava as sugestões no banco.</summary>
    public async Task GarantirAsync(IJSRuntime js)
    {
        _ref ??= DotNetObjectReference.Create(this);
        await js.InvokeVoidAsync("econMarina.iniciar", _ref);
    }

    /// <summary>Liga a chave do kit ("código|exame") ao laudo do banco e carrega sugestões, histórico e revisadas.</summary>
    public async Task VincularAsync(IJSRuntime js, string chave, long laudoId)
    {
        await GarantirAsync(js);
        await js.InvokeVoidAsync("econMarina.vincular", chave, laudoId);
    }

    [JSInvokable]
    public Task<string> Carregar(long laudoId) => Ponte().CarregarAsync(laudoId);

    [JSInvokable]
    public Task<string> Executar(long laudoId, string lote) => Ponte().ExecutarAsync(laudoId, lote);

    private PonteMarina Ponte() =>
        sessao.Banco is { } b && sessao.Usuario is { } u && u.Pode(Permissoes.MarinaUsar) ? new PonteMarina(b)
        : throw new RegraNegocioException("O seu perfil não usa a Marina. Se precisar, peça ao administrador.");

    public void Dispose() => _ref?.Dispose();
}
