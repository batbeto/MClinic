namespace Econcenter.Core.Celular;

/// <summary>Um envelope cifrado no correio (a nuvem não lê o conteúdo).</summary>
public sealed record Envelope(long Seq, string Canal, string Blob, DateTime Em);

/// <summary>
/// Correio do celular da Dra. (Parte 10): a nuvem (ou o PC, no Wi-Fi da clínica) só repassa envelopes cifrados de ponta a ponta entre o celular e a clínica.
///   • o celular deixa pedidos (com o token; aqui só o hash dele, o "canal");
///   • a clínica busca os pedidos, atende no PC e deixa as respostas no canal do celular;
///   • os dois lados esperam (long polling) até chegar algo, sem ficar perguntando.
/// Só canais que a clínica registrou (celulares ativos) entram. Tudo fica em memória por poucos minutos: nada de laudo em disco.
/// </summary>
public sealed class Correio
{
    public const int MaxPedido = 256 * 1024;            // um pedido do celular (texto cifrado)
    public const int MaxResposta = 24 * 1024 * 1024;    // uma resposta (o PDF do laudo vai aqui)
    private static readonly TimeSpan Validade = TimeSpan.FromMinutes(10);

    private readonly object _trava = new();
    private HashSet<string> _canais = [];
    private readonly List<Envelope> _pedidos = [];
    private readonly List<Envelope> _respostas = [];
    private long _seq;
    private TaskCompletionSource _novidade = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Quando a clínica passou aqui pela última vez (o celular mostra se o PC está ligado).</summary>
    public DateTime? ClinicaEm { get; private set; }
    public bool ClinicaOnline(DateTime agora) => ClinicaEm is { } e && agora - e < TimeSpan.FromSeconds(75);

    /// <summary>A clínica diz quais celulares estão autorizados (hash dos tokens). Desativado sai na hora.</summary>
    public void Canais(IEnumerable<string> canais)
    {
        lock (_trava)
        {
            _canais = canais.Where(c => c is { Length: 64 }).ToHashSet(StringComparer.Ordinal);
            _respostas.RemoveAll(r => !_canais.Contains(r.Canal));
            ClinicaEm = DateTime.UtcNow;
        }
    }

    public bool Autorizado(string canal)
    {
        lock (_trava) return _canais.Contains(canal);
    }

    /// <summary>Pedido do celular. Canal desconhecido ou grande demais → null.</summary>
    public long? Pedir(string canal, string blob, DateTime agora)
    {
        if (blob.Length is 0 or > MaxPedido) return null;
        lock (_trava)
        {
            if (!_canais.Contains(canal)) return null;
            Limpar(agora);
            if (_pedidos.Count(p => p.Canal == canal) >= 200) return null;
            var e = new Envelope(++_seq, canal, blob, agora);
            _pedidos.Add(e);
            Avisar();
            return e.Seq;
        }
    }

    /// <summary>Resposta da clínica para um celular (ou aviso "mudou").</summary>
    public long? Responder(string canal, string blob, DateTime agora)
    {
        if (blob.Length is 0 or > MaxResposta) return null;
        lock (_trava)
        {
            ClinicaEm = agora;
            if (!_canais.Contains(canal)) return null;
            Limpar(agora);
            var e = new Envelope(++_seq, canal, blob, agora);
            _respostas.Add(e);
            Avisar();
            return e.Seq;
        }
    }

    /// <summary>Último número usado (o celular começa a ouvir "a partir de agora").</summary>
    public long Ultimo { get { lock (_trava) return _seq; } }

    /// <summary>Pedidos depois de <paramref name="depois"/> (todos os celulares). Espera até chegar algo ou o tempo acabar.</summary>
    public Task<List<Envelope>> PedidosAsync(long depois, TimeSpan esperar, CancellationToken ct) =>
        EsperarAsync(() => { ClinicaEm = DateTime.UtcNow; return _pedidos.Where(p => p.Seq > depois).OrderBy(p => p.Seq).Take(50).ToList(); }, esperar, ct);

    /// <summary>Respostas de um celular depois de <paramref name="depois"/>.</summary>
    public Task<List<Envelope>> RespostasAsync(string canal, long depois, TimeSpan esperar, CancellationToken ct) =>
        EsperarAsync(() => _respostas.Where(r => r.Canal == canal && r.Seq > depois).OrderBy(r => r.Seq).Take(20).ToList(), esperar, ct);

    private async Task<List<Envelope>> EsperarAsync(Func<List<Envelope>> buscar, TimeSpan esperar, CancellationToken ct)
    {
        var fim = DateTime.UtcNow + esperar;
        while (true)
        {
            Task sinal;
            lock (_trava)
            {
                var l = buscar();
                if (l.Count > 0 || DateTime.UtcNow >= fim) return l;
                sinal = _novidade.Task;
            }
            var resta = fim - DateTime.UtcNow;
            if (resta <= TimeSpan.Zero) continue;
            try { await sinal.WaitAsync(resta, ct); }
            catch (TimeoutException) { }
        }
    }

    private void Avisar()
    {
        var antigo = _novidade;
        _novidade = new(TaskCreationOptions.RunContinuationsAsynchronously);
        antigo.TrySetResult();
    }

    private void Limpar(DateTime agora)
    {
        _pedidos.RemoveAll(p => agora - p.Em > Validade);
        _respostas.RemoveAll(r => agora - r.Em > Validade);
    }
}
