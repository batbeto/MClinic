using System.Text.Json;
using Npgsql;

namespace Econcenter.Dados;

/// <summary>
/// Tempo real entre os computadores: escuta o canal econ_mudancas (LISTEN/NOTIFY).
/// Ex.: a recepção marca um horário e a agenda da sala de exame atualiza sozinha.
/// Reconecta sozinha se a rede cair.
/// </summary>
public sealed class EscutaMudancas(string stringConexao, string estacaoAtual) : IAsyncDisposable
{
    public sealed record Mudanca(string Tabela, long? Id, string Acao, string? Estacao);

    public event Action<Mudanca>? AoMudar;

    private readonly CancellationTokenSource _cts = new();
    private Task? _laco;

    public void Iniciar() => _laco ??= Task.Run(() => LacoAsync(_cts.Token));

    private async Task LacoAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var con = new NpgsqlConnection(stringConexao);
                await con.OpenAsync(ct);
                con.Notification += (_, e) =>
                {
                    var m = Interpretar(e.Payload);
                    // Ignora o que esta própria estação fez (a tela já está atualizada)
                    if (m is not null && m.Estacao != estacaoAtual) AoMudar?.Invoke(m);
                };
                await using (var cmd = new NpgsqlCommand("LISTEN econ_mudancas", con))
                    await cmd.ExecuteNonQueryAsync(ct);
                while (!ct.IsCancellationRequested)
                    await con.WaitAsync(ct);
            }
            catch (OperationCanceledException) { return; }
            catch (NpgsqlException)
            {
                await Task.Delay(TimeSpan.FromSeconds(5), ct).ContinueWith(_ => { });
            }
        }
    }

    public static Mudanca? Interpretar(string json)
    {
        try
        {
            using var d = JsonDocument.Parse(json);
            var r = d.RootElement;
            string? S(string k) => r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            return new Mudanca(S("tabela") ?? "", long.TryParse(S("id"), out var id) ? id : null, S("acao") ?? "", S("estacao"));
        }
        catch (JsonException) { return null; }
    }

    public async ValueTask DisposeAsync()
    {
        await _cts.CancelAsync();
        if (_laco is not null) await _laco;
        _cts.Dispose();
    }
}
