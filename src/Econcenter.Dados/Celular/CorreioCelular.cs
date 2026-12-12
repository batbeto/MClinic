using Econcenter.Core.Celular;
using Econcenter.Dados.Nuvem;

namespace Econcenter.Dados.Celular;

/// <summary>Por onde passam os envelopes do celular: o serviço na nuvem ou o próprio PC no Wi-Fi da clínica.</summary>
public interface ICorreioCelular
{
    Task<long> CanaisAsync(IEnumerable<string> canais, CancellationToken ct);
    Task<List<(long Seq, string Canal, string Blob, DateTime Em)>> PedidosAsync(long depois, int esperarSeg, CancellationToken ct);
    Task ResponderAsync(string canal, string blob, CancellationToken ct);
}

/// <summary>Pelo serviço na nuvem (HTTPS + chave da API).</summary>
public sealed class CorreioNaNuvem(ClienteNuvem nuvem) : ICorreioCelular
{
    public Task<long> CanaisAsync(IEnumerable<string> canais, CancellationToken ct) => nuvem.CanaisCelularAsync(canais, ct);
    public Task<List<(long, string, string, DateTime)>> PedidosAsync(long depois, int esperarSeg, CancellationToken ct) => nuvem.PedidosCelularAsync(depois, esperarSeg, ct);
    public Task ResponderAsync(string canal, string blob, CancellationToken ct) => nuvem.ResponderCelularAsync(canal, blob, ct);
}

/// <summary>No próprio PC (Wi-Fi da clínica): o mesmo correio da nuvem, em memória neste processo.</summary>
public sealed class CorreioLocal(Correio correio) : ICorreioCelular
{
    public Task<long> CanaisAsync(IEnumerable<string> canais, CancellationToken ct) { correio.Canais(canais); return Task.FromResult(correio.Ultimo); }
    public async Task<List<(long, string, string, DateTime)>> PedidosAsync(long depois, int esperarSeg, CancellationToken ct) =>
        (await correio.PedidosAsync(depois, TimeSpan.FromSeconds(esperarSeg), ct)).Select(e => (e.Seq, e.Canal, e.Blob, e.Em)).ToList();
    public Task ResponderAsync(string canal, string blob, CancellationToken ct) { correio.Responder(canal, blob, DateTime.UtcNow); return Task.CompletedTask; }
}
