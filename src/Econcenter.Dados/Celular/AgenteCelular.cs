using System.Text.Json.Nodes;
using Econcenter.Core.Dominio;
using Econcenter.Dados.Conhecimento;
using Econcenter.Dados.Impressao;
using Econcenter.Dados.Marina;
using Econcenter.Dados.Repositorios;

namespace Econcenter.Dados.Celular;

/// <summary>
/// Atende os pedidos do celular da Dra. (Parte 10), do lado da clínica. O celular não aplica nada: pede, e aqui (no PC) os mesmos
/// repositórios do PC gravam — sugestões e decisões pela PonteMarina (conflito vira o aviso padrão), confirmar o exame, fila de
/// impressão do PC e o mesmo PdfLaudo do PC. <paramref name="banco"/> é a "estação" do celular (CEL-…, com o usuário dele).
/// Pedido: { id, t, … } → resposta { id, ok, erro?, … }.
/// </summary>
public sealed class AgenteCelular(BancoEconcenter banco, long usuarioId)
{
    private static readonly QuemPediu PeloCelular = new("celular", "voz");

    public async Task<JsonObject> ProcessarAsync(JsonObject pedido, CancellationToken ct = default)
    {
        var id = pedido["id"]?.GetValue<string>();
        JsonObject r;
        try
        {
            r = Txt(pedido, "t") switch
            {
                "dados" => new() { ["dados"] = JsonNode.Parse(await ConhecimentoKit.DadosAsync(banco, ct)) },
                "fila" => new() { ["fila"] = await FilaAsync(ct) },
                "abrir" => await AbrirAsync(Txt(pedido, "code"), pedido["exame"]?.GetValue<string>(), ct),
                "comecar" => await ComecarAsync(Txt(pedido, "code"), ct),
                "carregar" => new() { ["estado"] = JsonNode.Parse(await new PonteMarina(banco).CarregarAsync(Laudo(pedido), ct)) },
                "lote" => new() { ["res"] = JsonNode.Parse(await new PonteMarina(banco).ExecutarAsync(Laudo(pedido), pedido["lote"]!.ToJsonString(), ct)) },
                "finalizar" => await FinalizarAsync(Laudo(pedido), Forma(pedido), ct),
                "fila_pc" => await FilaDoPcAsync(Laudo(pedido), ct),
                "enderecos" => new() { ["enderecos"] = new JsonArray([.. (await ServidorWifi.AbertosAsync(banco, ct)).Select(e => (JsonNode)e)]) },
                "ordem" => await OrdemAsync(pedido["codes"]!.AsArray().Select(c => c!.GetValue<string>()).ToList(), ct),
                "pdf" => await PdfAsync(Laudo(pedido), pedido["modo"]?.GetValue<string>() == "imprimir" ? "celular" : "pdf", ct),
                var t => throw new RegraNegocioException($"Pedido do celular desconhecido: {t}."),
            };
            r["ok"] = true;
        }
        catch (ConflitoEdicaoException) { r = new() { ["ok"] = false, ["erro"] = PonteMarina.ConflitoSugestao }; }
        catch (RegraNegocioException ex) { r = new() { ["ok"] = false, ["erro"] = ex.Message }; }
        catch (Npgsql.PostgresException ex) when (ex.SqlState == "23514") { r = new() { ["ok"] = false, ["erro"] = ex.MessageText }; }
        catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException or FormatException or NullReferenceException or System.Text.Json.JsonException)
        {
            r = new() { ["ok"] = false, ["erro"] = "Pedido do celular incompleto." };
        }
        r["id"] = id;
        return r;
    }

    private static string Txt(JsonObject o, string k) => o[k]?.GetValue<string>() ?? throw new KeyNotFoundException(k);
    private static long Laudo(JsonObject o) => o["laudo"]?.GetValue<long>() ?? throw new KeyNotFoundException("laudo");
    private static QuemPediu Forma(JsonObject o) => new("celular", o["forma"]?.GetValue<string>() is "texto" or "clique" ? o["forma"]!.GetValue<string>() : "voz");

    /// <summary>A fila do dia, como no PC ("A laudar hoje").</summary>
    private async Task<JsonNode> FilaAsync(CancellationToken ct) =>
        JsonNode.Parse(TelaKit.Pacientes(await FilaLaudosRepositorio.HojeAsync(banco, DateOnly.FromDateTime(DateTime.Today), ct)))!;

    private async Task<(ItemFilaLaudo Item, List<ExameParaLaudar> Exames)> AtendimentoAsync(string codigo, CancellationToken ct)
    {
        var item = (await FilaLaudosRepositorio.HojeAsync(banco, DateOnly.FromDateTime(DateTime.Today), ct)).FirstOrDefault(f => f.AtendimentoCodigo == codigo)
                   ?? throw new RegraNegocioException("Esse paciente não está na fila de hoje.");
        return (item, await LaudoRepositorio.ExamesAsync(banco, item.AtendimentoId, ct));
    }

    /// <summary>
    /// Abre o exame no celular: o laudo no formato do kit (contexto), o id e as sugestões/histórico (estado). Não pega a trava
    /// "em edição" (ela é do PC); se o laudo ainda não existe, cria do modelo e solta a trava na hora.
    /// </summary>
    private async Task<JsonObject> AbrirAsync(string codigo, string? exame, CancellationToken ct)
    {
        var (item, exames) = await AtendimentoAsync(codigo, ct);
        if (item.Status == StatusAtendimento.Aguardando) return new() { ["comecar"] = true };
        var e = exames.FirstOrDefault(x => x.Exame == exame) ?? exames.FirstOrDefault() ?? throw new RegraNegocioException("Esse atendimento não tem exame.");
        var laudoId = e.LaudoId;
        if (laudoId is null)
        {
            var aberto = await LaudoRepositorio.AbrirAsync(banco, e.AtendimentoExameId, usuarioId, ct);
            laudoId = aberto.Laudo.Id;
            await LaudoRepositorio.LiberarAsync(banco, laudoId.Value, ct);   // a trava é do PC
        }
        var laudo = await LaudoRepositorio.LerAsync(banco, laudoId.Value, ct) ?? throw new RegraNegocioException("Laudo não encontrado.");
        var cab = await LaudoRepositorio.CabecalhoAsync(banco, item.AtendimentoId, ct) ?? throw new RegraNegocioException("Atendimento não encontrado.");
        var ctx = TelaKit.Contexto(cab.AtendimentoCodigo, cab.PacienteNome, laudo, exames.Select(x => x.Exame), travadoEmOutro: false);
        if (ctx is null) throw new RegraNegocioException("Esse laudo é de texto livre: abra no PC.");
        return new()
        {
            ["laudo"] = laudo.Id, ["ctx"] = JsonNode.Parse(ctx),
            ["estado"] = JsonNode.Parse(await new PonteMarina(banco).CarregarAsync(laudo.Id, ct)),
        };
    }

    /// <summary>"Sim, pode começar": o mesmo "Começar atendimento" do PC (a recepção vê na Agenda) e abre o primeiro exame.</summary>
    private async Task<JsonObject> ComecarAsync(string codigo, CancellationToken ct)
    {
        var (item, exames) = await AtendimentoAsync(codigo, ct);
        if (item.Status == StatusAtendimento.Aguardando) await AgendaRepositorio.AvancarAsync(banco, item.AtendimentoId, StatusAtendimento.Atendendo, ct);
        return await AbrirAsync(codigo, exames.FirstOrDefault()?.Exame, ct);
    }

    /// <summary>"Confirmar laudo" pelo celular: o mesmo "Laudo pronto" do PC (só sem amarelo), com "celular" no histórico.</summary>
    private async Task<JsonObject> FinalizarAsync(long laudoId, QuemPediu quem, CancellationToken ct)
    {
        var l = await LaudoRepositorio.LerAsync(banco, laudoId, ct) ?? throw new RegraNegocioException("Laudo não encontrado.");
        await MarinaRepositorio.FinalizarAsync(banco, l, quem, ct);
        return new() { ["aviso"] = "Laudo confirmado, Doutora!", ["estado"] = JsonNode.Parse(await new PonteMarina(banco).CarregarAsync(laudoId, ct)) };
    }

    /// <summary>"Mudar a ordem ‹ ›" pelo celular: a mesma ordem da fila do PC (ordem_fila_laudo).</summary>
    private async Task<JsonObject> OrdemAsync(List<string> codigos, CancellationToken ct)
    {
        var fila = (await FilaLaudosRepositorio.HojeAsync(banco, DateOnly.FromDateTime(DateTime.Today), ct)).Where(f => f.Status != StatusAtendimento.Finalizado).ToList();
        var ids = codigos.Select(c => fila.FirstOrDefault(f => f.AtendimentoCodigo == c)?.AtendimentoId).OfType<long>().ToList();
        ids.AddRange(fila.Select(f => f.AtendimentoId).Where(id => !ids.Contains(id)));
        await FilaLaudosRepositorio.ReordenarAsync(banco, ids, ct);
        return new();
    }

    private async Task<JsonObject> FilaDoPcAsync(long laudoId, CancellationToken ct)
    {
        await ImpressaoRepositorio.PorNaFilaDoPcAsync(banco, laudoId, ct);
        return new() { ["aviso"] = "Pronto! Está na fila do PC." };
    }

    /// <summary>"PDF" / "Imprimir no celular": o MESMO PdfLaudo do PC, só de laudo confirmado.</summary>
    private async Task<JsonObject> PdfAsync(long laudoId, string saida, CancellationToken ct)
    {
        var l = await LaudoRepositorio.LerAsync(banco, laudoId, ct) ?? throw new RegraNegocioException("Laudo não encontrado.");
        if (!l.Fechado) throw new RegraNegocioException("Primeiro confirme o laudo, Doutora.");
        var atendimento = await LaudoRepositorio.AtendimentoDoExameAsync(banco, l.AtendimentoExameId, ct) ?? throw new RegraNegocioException("Atendimento não encontrado.");
        var cab = await LaudoRepositorio.CabecalhoAsync(banco, atendimento, ct) ?? throw new RegraNegocioException("Atendimento não encontrado.");
        var (dados, logo) = await ClinicaRepositorio.ObterAsync(banco, ct);
        var pdf = await Task.Run(() => PdfLaudo.Gerar(new DocumentoLaudo(dados, logo?.Bytes, cab, l)), ct);
        await ImpressaoRepositorio.RegistrarNoCelularAsync(banco, laudoId, saida, PeloCelular, ct);
        var nome = string.Concat($"Laudo {l.Codigo} {cab.PacienteNome}".Where(c => !Path.GetInvalidFileNameChars().Contains(c)));
        return new() { ["nome"] = nome + ".pdf", ["pdf"] = Convert.ToBase64String(pdf) };
    }
}
