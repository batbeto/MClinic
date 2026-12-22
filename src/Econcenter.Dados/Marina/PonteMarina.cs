using System.Text.Json;
using System.Text.Json.Nodes;
using Econcenter.Core.Dominio;
using Econcenter.Dados.Repositorios;

using Econcenter.Core.Laudo;

namespace Econcenter.Dados.Marina;

/// <summary>
/// Ponte entre o kit da Marina (JS, no WebView2) e o <see cref="MarinaRepositorio"/>. O JS só pede; aqui se decide e grava.
/// Fala JSON para o JS não depender dos tipos do C# (no app, quem chama é o <c>MarinaPonte</c> do Desktop; nos testes, direto).
///
/// O JS manda um lote por vez, na ordem em que as coisas aconteceram na tela:
/// <code>
/// { "ids": { "p1": [12, 1] },                       // id do kit → [id no banco, versão vista]
///   "ops": [ { "op": "propor",   "js": "p2", "prop": { …sugestão do kit… }, "quem": { "onde": "pc", "origem": "voz" } },
///            { "op": "aplicar",  "js": "p3", "prop": { … } },               // botões da Doutora: entra direto
///            { "op": "editar",   "js": "p1", "nova": { "t": "…", "c": [], "v": {} } },
///            { "op": "decidir",  "acao": "confirmar" | "rejeitar", "js": ["p1", "p2"] },
///            { "op": "retirar",  "js": "p1" },                              // tirou sem decidir
///            { "op": "revisar",  "est": "Fígado", "on": true },
///            { "op": "desfazer" },
///            { "op": "registrar", "acao": "conflito", "txt": "…" } ] }
/// </code>
/// Cada passo é uma transação do repositório. Se um falhar, os seguintes não rodam (dependem dele), e a resposta traz o
/// estado do banco para o JS se acertar. Resposta: <c>{ ids, erro: { op, msg, conflito } | null, disse: [], estado | null }</c>.
/// </summary>
public sealed class PonteMarina(BancoEconcenter banco)
{
    /// <summary>Parte 09: a sugestão mudou (ou foi decidida) em outro computador/celular antes da decisão; nada foi gravado.</summary>
    public const string ConflitoSugestao = "Esta sugestão foi alterada em outro computador. Não mexi.";

    private static readonly JsonSerializerOptions Js = new() { WriteIndented = false };

    /// <summary>Sugestões pendentes, histórico e revisadas do laudo, no formato do kit (cada sugestão com "_bd"/"_bv").</summary>
    public async Task<string> CarregarAsync(long laudoId, CancellationToken ct = default) =>
        (await EstadoAsync(laudoId, ct)).ToJsonString(Js);

    public async Task<string> ExecutarAsync(long laudoId, string loteJson, CancellationToken ct = default)
    {
        var lote = JsonNode.Parse(loteJson) as JsonObject ?? throw new RegraNegocioException("Pedido da Marina sem conteúdo.");
        var ids = new Dictionary<string, (long Id, int Versao)>();
        if (lote["ids"] is JsonObject m)
            foreach (var (k, v) in m)
                if (v is JsonArray a && a.Count == 2) ids[k] = (a[0]!.GetValue<long>(), a[1]!.GetValue<int>());
        var novos = new JsonObject();
        var disse = new JsonArray();
        JsonObject? erro = null;
        var recarregar = false;
        var ops = lote["ops"] as JsonArray ?? [];

        for (var i = 0; i < ops.Count && erro is null; i++)
        {
            if (ops[i] is not JsonObject op) continue;
            var quem = Quem(op["quem"]);
            try
            {
                switch (Txt(op, "op"))
                {
                    case "propor":
                    case "aplicar":
                    {
                        var l = await LaudoAsync(laudoId, ct);
                        var p = TradutorKit.DeKit(Obj(op, "prop"), l, quem);
                        var aplicar = Txt(op, "op") == "aplicar";
                        var id = aplicar ? await MarinaRepositorio.AplicarDiretoAsync(banco, p, quem with { Forma = "clique" }, ct)
                                         : await MarinaRepositorio.ProporAsync(banco, p, quem, ct);
                        var v = (await MarinaRepositorio.LerAsync(banco, id, ct))!.VersaoLinha;
                        Guardar(Txt(op, "js"), id, v);
                        break;
                    }
                    case "editar":
                    {
                        var (id, v) = Id(Txt(op, "js"));
                        var nova = LinhaNova.DeJson(Obj(op, "nova").ToJsonString()) ?? throw new RegraNegocioException("A sugestão está sem o texto.");
                        Guardar(Txt(op, "js"), id, await MarinaRepositorio.EditarAsync(banco, id, v, nova, quem, ct));
                        break;
                    }
                    case "decidir":
                    {
                        var vistas = new Dictionary<long, int>();
                        foreach (var js in op["js"] as JsonArray ?? []) { var (id, v) = Id(js?.GetValue<string>()); vistas[id] = v; }
                        var confirmar = Txt(op, "acao") == "confirmar";
                        if (confirmar && vistas.Count > 1)   // em lote (voz, Marina ou celular), número ou lado nunca entra
                            foreach (var p in await MarinaRepositorio.PendentesAsync(banco, laudoId, ct))
                                if (vistas.ContainsKey(p.Id) && SaidaSegura.ConfirmaUmaPorUma(p.Estrutura, SemChaves(p.AlvoTexto), SemChaves(p.Nova?.Texto),
                                        p.Nova?.Valores is { } v ? string.Join(' ', v.Values) : null, p.Linhas is { } ls ? SemChaves(string.Join(' ', ls.Select(x => x.Texto))) : null))
                                    vistas.Remove(p.Id);
                        await MarinaRepositorio.DecidirAsync(banco, laudoId, vistas, confirmar, quem, ct);
                        break;
                    }
                    case "retirar":
                    {
                        var (id, v) = Id(Txt(op, "js"));
                        await MarinaRepositorio.RetirarAsync(banco, id, v, quem, ct);
                        break;
                    }
                    case "revisar":
                    {
                        var e = TradutorKit.Estrutura(await LaudoAsync(laudoId, ct), Txt(op, "est"))?.Id
                                ?? throw new RegraNegocioException("Estrutura não encontrada neste laudo.");
                        await MarinaRepositorio.RevisarAsync(banco, laudoId, e, op["on"]?.GetValue<bool>() ?? true, quem, ct);
                        break;
                    }
                    case "desfazer":
                    {
                        var r = await MarinaRepositorio.DesfazerAsync(banco, laudoId, quem, ct);
                        disse.Add(r ?? "Não tem nada para desfazer neste laudo.");
                        recarregar = true;   // o kit não sabe o que o banco desfez: recebe o estado inteiro
                        break;
                    }
                    case "registrar":
                        await MarinaRepositorio.RegistrarAsync(banco, laudoId, Txt(op, "acao") ?? "conflito", Txt(op, "txt"), quem, ct);
                        break;
                    default:
                        throw new RegraNegocioException($"Pedido da Marina desconhecido: {Txt(op, "op")}.");
                }
            }
            catch (Exception ex) when (ex is ConflitoEdicaoException or RegraNegocioException
                                       || ex is Npgsql.PostgresException { SqlState: "23514" })   // regra do banco (ex.: laudo assinado)
            {
                var conflito = ex is ConflitoEdicaoException;
                erro = new JsonObject
                {
                    ["op"] = i, ["conflito"] = conflito,
                    ["msg"] = conflito ? ConflitoSugestao
                                       : ex is Npgsql.PostgresException pg ? pg.MessageText : ex.Message,
                };
            }
        }

        var resposta = new JsonObject { ["ids"] = novos, ["erro"] = erro, ["disse"] = disse };
        if (erro is not null || recarregar) resposta["estado"] = await EstadoAsync(laudoId, ct);
        return resposta.ToJsonString(Js);

        void Guardar(string? js, long id, int v)
        {
            if (js is null) return;
            ids[js] = (id, v);
            novos[js] = new JsonArray(id, v);
        }

        (long, int) Id(string? js) =>
            js is not null && ids.TryGetValue(js, out var x) ? x
            : throw new ConflitoEdicaoException("marina_propostas", 0);   // o kit fala de uma sugestão que o banco não conhece
    }

    // ------------------------------------------------------------------ estado no formato do kit

    private async Task<JsonObject> EstadoAsync(long laudoId, CancellationToken ct)
    {
        var l = await LaudoAsync(laudoId, ct);
        var props = new JsonArray();
        foreach (var p in await MarinaRepositorio.PendentesAsync(banco, laudoId, ct))
        {
            var k = TradutorKit.ParaKit(p, l);
            k["_bd"] = p.Id;
            k["_bv"] = p.VersaoLinha;
            props.Add(k);
        }
        var hist = new JsonArray();
        foreach (var h in await MarinaRepositorio.HistoricoAsync(banco, laudoId, ct))
        {
            var em = DateTime.SpecifyKind(h.Em, DateTimeKind.Utc);
            var e = new JsonObject
            {
                ["acao"] = h.Acao, ["est"] = h.Estrutura ?? (h.PropostaId is null ? "Laudo" : "Conclusão"), ["txt"] = h.Texto,
                ["em"] = em.ToLocalTime().ToString("HH:mm"), ["ts"] = new DateTimeOffset(em).ToUnixTimeMilliseconds(),
                ["onde"] = h.Onde, ["origem"] = h.Forma,
            };
            if (h.PropostaId is { } pid) e["_bd"] = pid;
            hist.Add(e);
        }
        var rev = new JsonObject();
        foreach (var (_, nome, em) in await MarinaRepositorio.RevisadasAsync(banco, laudoId, ct))
            rev[nome] = DateTime.SpecifyKind(em, DateTimeKind.Utc).ToLocalTime().ToString("HH:mm");
        return new JsonObject { ["laudo"] = laudoId, ["propostas"] = props, ["historico"] = hist, ["revisadas"] = rev };
    }

    // ------------------------------------------------------------------ apoio

    private async Task<LaudoEdicao> LaudoAsync(long laudoId, CancellationToken ct) =>
        await LaudoRepositorio.LerAsync(banco, laudoId, ct) ?? throw new RegraNegocioException("Laudo não encontrado.");

    /// <summary>{ onde: pc|celular|agenda, origem: voz|texto|clique } do kit → QuemPediu (valores fora da lista viram pc/texto).</summary>
    public static QuemPediu Quem(JsonNode? q)
    {
        var o = q as JsonObject;
        var onde = o is null ? null : Txt(o, "onde");
        var forma = o is null ? null : Txt(o, "origem");
        if (forma == "manual") forma = "clique";   // no kit, "manual" = botão da Doutora
        return new QuemPediu(onde is "pc" or "celular" or "agenda" ? onde : "pc", forma is "voz" or "texto" or "clique" ? forma : "texto");
    }

    private static string? Txt(JsonObject o, string campo) => o[campo] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private static JsonObject Obj(JsonObject o, string campo) =>
        o[campo] as JsonObject ?? throw new RegraNegocioException("Pedido da Marina incompleto (falta " + campo + ").");
    /// <summary>"{c1}" é o lugar de um campo, não um número do laudo.</summary>
    private static string? SemChaves(string? t) => t is null ? null : System.Text.RegularExpressions.Regex.Replace(t, @"\{c\d+\}", "_");
}
