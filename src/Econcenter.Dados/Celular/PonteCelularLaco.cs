using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Econcenter.Dados.Nuvem;

namespace Econcenter.Dados.Celular;

/// <summary>
/// A ponte do celular do lado da clínica (Parte 10): busca na nuvem os pedidos cifrados dos celulares autorizados, atende
/// com o <see cref="AgenteCelular"/> (cada celular como uma "estação" com o usuário dele) e devolve a resposta cifrada.
/// Quando algo muda no banco (laudo, sugestão, fila, impressão), avisa os celulares ("mudou") para eles atualizarem.
/// Um computador só faz isso por vez: quem pegar a trava do banco (pg_try_advisory_lock). Os outros ficam esperando a vez.
/// O app (Desktop) liga isto depois do login; erro de rede só faz tentar de novo.
/// </summary>
/// <param name="local">No Wi-Fi da clínica: o correio deste PC (sem nuvem e sem trava: cada PC atende quem fala com ele).</param>
public sealed class PonteCelularLaco(BancoEconcenter banco, Func<HttpClient>? http = null, Econcenter.Core.Celular.Correio? local = null) : IAsyncDisposable
{
    private const long Trava = 7_510_042_010;   // número fixo da trava "ponte do celular"
    private static readonly string[] Tabelas = ["atendimentos", "atendimento_exames", "laudos", "marina_propostas", "marina_historico", "laudo_impressoes"];

    private readonly ConcurrentDictionary<long, BancoEconcenter> _estacoes = new();
    private readonly Dictionary<long, DateTime> _acesso = [];
    private CancellationTokenSource? _cts;
    private Task? _laco;
    private volatile bool _mudou, _recarregar;
    private volatile CancellationTokenSource? _espera;   // a espera por pedidos; mudança no banco corta (o aviso sai na hora)

    /// <summary>"Atendendo os celulares" / "Outro computador atende" / o último problema. Só para a tela de Integrações.</summary>
    public string Situacao { get; private set; } = "Desligada";

    public void Iniciar()
    {
        if (_laco is not null) return;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _laco = Task.Run(() => LacoAsync(ct), ct);
    }

    private async Task LacoAsync(CancellationToken ct)
    {
        await Task.Delay(TimeSpan.FromSeconds(3), ct);
        while (!ct.IsCancellationRequested)
        {
            var espera = TimeSpan.FromSeconds(60);
            try { espera = await RodadaAsync(ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                Situacao = ex is Econcenter.Core.Dominio.RegraNegocioException r ? r.Message + " Tenta de novo em 20 segundos."
                         : "Sem conexão com o serviço na nuvem: tenta de novo em 20 segundos.";
                espera = TimeSpan.FromSeconds(20);
            }
            try { await Task.Delay(espera, ct); } catch (OperationCanceledException) { return; }
        }
    }

    /// <summary>Uma "rodada": pega a trava e atende até a lista de celulares mudar (a cada minuto confere de novo).</summary>
    private async Task<TimeSpan> RodadaAsync(CancellationToken ct)
    {
        var celulares = await CelularesRepositorio.AtivosAsync(banco, ct);
        if (local is not null) return await AtenderComAsync(new CorreioLocal(local), celulares, ct);
        var (cfg, _) = await ConfigNuvem.LerAsync(banco, ct);
        if (!cfg.Pronta) { Situacao = "Sem serviço na nuvem (o celular funciona no Wi-Fi da clínica)."; return TimeSpan.FromMinutes(2); }
        if (celulares.Count == 0) { Situacao = "Nenhum celular autorizado."; return TimeSpan.FromMinutes(1); }

        await using var travaCon = await banco.AbrirAsync(ct);   // a trava vale enquanto esta conexão estiver aberta
        await using (var c = new Npgsql.NpgsqlCommand($"SELECT pg_try_advisory_lock({Trava})", travaCon))
            if (await c.ExecuteScalarAsync(ct) is not true) { Situacao = "Outro computador da clínica está atendendo os celulares."; return TimeSpan.FromMinutes(1); }

        using var cliente = http?.Invoke() ?? new HttpClient { Timeout = TimeSpan.FromSeconds(45) };
        return await AtenderComAsync(new CorreioNaNuvem(new ClienteNuvem(cfg, cliente)), celulares, ct);
    }

    /// <summary>Atende por um minuto pelo correio dado (nuvem ou Wi-Fi) e volta para conferir a lista de celulares.</summary>
    private async Task<TimeSpan> AtenderComAsync(ICorreioCelular nuvem, List<CelularAtivo> celulares, CancellationToken ct)
    {
        var cursor = await nuvem.CanaisAsync(celulares.Select(c => c.Canal), ct);
        if (celulares.Count == 0) { Situacao = "Nenhum celular autorizado."; return TimeSpan.FromMinutes(1); }
        var porCanal = celulares.ToDictionary(c => c.Canal);
        Situacao = local is null ? $"Atendendo {celulares.Count} celular(es) pela nuvem." : $"Atendendo {celulares.Count} celular(es) no Wi-Fi da clínica.";

        // ouve tudo (também o que este computador grava), para avisar os celulares
        await using var escuta = banco.ComoEstacao("PONTE-CELULAR").CriarEscuta();
        escuta.AoMudar += m =>
        {
            if (m.Tabela == "celulares") _recarregar = true;          // autorizou/desativou: relê a lista já (não espera o minuto)
            else if (Tabelas.Contains(m.Tabela)) _mudou = true;
            else return;
            try { _espera?.Cancel(); } catch (ObjectDisposedException) { }
        };
        escuta.Iniciar();

        var ate = DateTime.UtcNow.AddMinutes(1);
        _recarregar = false;
        while (DateTime.UtcNow < ate && !ct.IsCancellationRequested && !_recarregar)
        {
            List<(long Seq, string Canal, string Blob, DateTime Em)> pedidos = [];
            using (var espera = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                _espera = espera;
                try { if (!_mudou && !_recarregar) pedidos = await nuvem.PedidosAsync(cursor, 15, espera.Token); }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested) { /* mudou algo: avisa já */ }
                finally { _espera = null; }
            }
            foreach (var (seq, canal, blob, em) in pedidos)
            {
                cursor = Math.Max(cursor, seq);
                if (!porCanal.TryGetValue(canal, out var cel) || DateTime.UtcNow - em.ToUniversalTime() > TimeSpan.FromMinutes(1)) continue;   // velho: o celular já desistiu
                await AtenderAsync(nuvem, cel, blob, ct);
            }
            if (_mudou)
            {
                _mudou = false;
                foreach (var cel in celulares)
                    await nuvem.ResponderAsync(cel.Canal, CifraCelular.Cifrar(cel.Chave, """{"t":"mudou"}"""), ct);
            }
        }
        return TimeSpan.Zero;   // volta já (e confere a lista de celulares)
    }

    /// <summary>Abre o envelope, atende com a "estação" do celular e devolve a resposta cifrada. Envelope que não abre é ignorado.</summary>
    public async Task AtenderAsync(ICorreioCelular nuvem, CelularAtivo cel, string blob, CancellationToken ct)
    {
        JsonObject pedido;
        try { pedido = JsonNode.Parse(CifraCelular.Decifrar(cel.Chave, blob)) as JsonObject ?? throw new InvalidDataException(); }
        catch (Exception ex) when (ex is InvalidDataException or System.Text.Json.JsonException) { return; }
        var resposta = await AtenderAsync(cel, pedido, ct);
        await nuvem.ResponderAsync(cel.Canal, CifraCelular.Cifrar(cel.Chave, resposta.ToJsonString()), ct);
    }

    /// <summary>Atende um pedido já aberto (os testes usam direto, sem a nuvem).</summary>
    public async Task<JsonObject> AtenderAsync(CelularAtivo cel, JsonObject pedido, CancellationToken ct)
    {
        // V018: o banco só deixa a ponte agir como o dono do celular se quem está neste PC for o próprio dono
        if (banco.UsuarioId is { } noPc && noPc != cel.UsuarioId)
            return new JsonObject
            {
                ["ok"] = false,
                ["erro"] = "Este celular só funciona pelo computador em que o dono dele está conectado.",
                ["id"] = pedido["id"]?.DeepClone(),
            };
        var estacao = _estacoes.GetOrAdd(cel.Id, _ =>
        {
            var b = banco.ComoEstacao($"Celular {cel.Codigo}");
            b.DefinirUsuario(cel.UsuarioId);
            b.DefinirCelular(cel.Id);   // V017: o banco confere a sessão do PC e o celular ativo
            return b;
        });
        if (!_acesso.TryGetValue(cel.Id, out var ultimo) || DateTime.UtcNow - ultimo > TimeSpan.FromMinutes(1))
        {
            _acesso[cel.Id] = DateTime.UtcNow;
            try { await CelularesRepositorio.RegistrarAcessoAsync(estacao, cel.Id, ct); } catch (Npgsql.NpgsqlException) { /* não atrapalha o pedido */ }
        }
        return await new AgenteCelular(estacao, cel.UsuarioId).ProcessarAsync(pedido, ct);
    }

    public async ValueTask DisposeAsync()
    {
        if (_cts is not null)
        {
            await _cts.CancelAsync();
            try { if (_laco is not null) await _laco; } catch (OperationCanceledException) { }
            _cts.Dispose();
            (_cts, _laco) = (null, null);
        }
        foreach (var b in _estacoes.Values) await b.DisposeAsync();
        _estacoes.Clear();
        Situacao = "Desligada";
    }
}
