using System.Text.Json.Nodes;
using Econcenter.Core.Dominio;
using Econcenter.Dados.Repositorios;

namespace Econcenter.Dados.Marina;

/// <summary>
/// Tradução entre a sugestão do kit da Marina (docs/marina/kit.js: estrutura pelo nome, linha pelo texto) e a
/// <see cref="PropostaMarina"/> do banco (ids estáveis). O kit continua igual ao protótipo; quem traduz é o C#, olhando
/// o laudo do jeito que está agora. Não toca no banco.
/// </summary>
public static class TradutorKit
{
    // ------------------------------------------------------------------ kit → banco

    /// <summary>Sugestão do kit ({tipo, est, alvo, nova, aposT, modo, ref, com, ordem, linhas…}) → PropostaMarina com ids.</summary>
    public static PropostaMarina DeKit(JsonObject k, LaudoEdicao l, QuemPediu quem)
    {
        ArgumentNullException.ThrowIfNull(k);
        ArgumentNullException.ThrowIfNull(l);
        var tipo = Texto(k, "tipo") ?? throw new RegraNegocioException("A sugestão está sem o tipo.");
        var nomeEst = Texto(k, "est");
        var e = Estrutura(l, nomeEst);
        var p = new PropostaMarina
        {
            LaudoId = l.Id, Origem = quem.Onde, Forma = quem.Forma, Tipo = tipo,
            Estrutura = e?.Nome ?? nomeEst, EstruturaId = e?.Id,
            Nova = Linha(k["nova"]), Falado = Texto(k, "falou"),
        };
        switch (tipo)
        {
            case TipoProposta.Incluir:
                if (Texto(k, "aposT") is { } apos) return p with { RefLinhaId = IdLinha(e, apos), Destino = "apos" };
                if (Texto(k, "antesT") is { } antes) return p with { RefLinhaId = IdLinha(e, antes), Destino = "antes" };
                return Logico(k, "inicio") ? p with { Destino = "inicio" } : p;
            case TipoProposta.Trocar:
            case TipoProposta.Tirar:
            {
                var alvo = Texto(k, "alvo") ?? throw Sumiu();
                return p with { LinhaId = IdLinha(e, alvo), AlvoTexto = alvo };
            }
            case TipoProposta.Normal:
            case TipoProposta.Restaurar:
                return p with { Linhas = k["linhas"] is JsonArray ls ? [.. ls.Select(Linha).OfType<LinhaNova>()] : [] };
            case TipoProposta.TirarEstrutura:
                return p with { EstruturaId = e?.Id ?? throw Sumiu() };
            case TipoProposta.IncluirEstrutura:
            {
                var pos = Texto(k, "pos");
                return p with
                {
                    EstruturaId = null, Estrutura = nomeEst,
                    PosicaoApos = pos == "inicio" ? "inicio" : null,
                    RefEstruturaId = pos is null or "inicio" ? null : Estrutura(l, pos)?.Id,
                };
            }
            case TipoProposta.Conclusao:
                // como o protótipo: "trocar", ou acrescentar — a não ser que a conclusão seja a normal (ou vazia), que é trocada
                return p with { Estrutura = null, EstruturaId = null, Modo = Texto(k, "modo") == "trocar" || ConclusaoNormal(l.Conclusao) ? "trocar" : "acrescentar" };
            case TipoProposta.Mover:
            {
                var alvo = Texto(k, "alvo") ?? throw Sumiu();
                var modo = Destino(Texto(k, "modo"));
                return p with
                {
                    LinhaId = IdLinha(e, alvo), AlvoTexto = alvo, Destino = modo,
                    RefLinhaId = modo is "antes" or "apos" ? IdLinha(e, Texto(k, "ref") ?? throw Sumiu()) : null,
                };
            }
            case TipoProposta.TrocarPosicao:
            {
                var alvo = Texto(k, "alvo") ?? throw Sumiu();
                return p with { LinhaId = IdLinha(e, alvo), AlvoTexto = alvo, RefLinhaId = IdLinha(e, Texto(k, "com") ?? throw Sumiu()) };
            }
            case TipoProposta.MoverEstrutura:
            {
                var modo = Destino(Texto(k, "modo"));
                return p with
                {
                    EstruturaId = e?.Id ?? throw Sumiu(), Destino = modo,
                    RefEstruturaId = modo is "antes" or "apos" ? Estrutura(l, Texto(k, "ref"))?.Id ?? throw Sumiu() : null,
                };
            }
            case TipoProposta.TrocarEstruturas:
                return p with { EstruturaId = e?.Id ?? throw Sumiu(), RefEstruturaId = Estrutura(l, Texto(k, "com"))?.Id ?? throw Sumiu() };
            case TipoProposta.OrdenarEstruturas:
                return p with
                {
                    Estrutura = nomeEst, EstruturaId = null,
                    Ordem = k["ordem"] is JsonArray o ? [.. o.Select(x => Estrutura(l, x?.GetValue<string>())?.Id).OfType<long>()] : [],
                };
            default:
                throw new RegraNegocioException($"Sugestão de tipo desconhecido: {tipo}.");
        }
    }

    // ------------------------------------------------------------------ banco → kit

    /// <summary>PropostaMarina → sugestão no formato do kit (para a tela e a voz). O id do kit quem põe é a ponte.</summary>
    public static JsonObject ParaKit(PropostaMarina p, LaudoEdicao l)
    {
        ArgumentNullException.ThrowIfNull(p);
        ArgumentNullException.ThrowIfNull(l);
        var est = p.EstruturaId is { } eid ? l.Estruturas.FirstOrDefault(x => x.Id == eid)?.Nome ?? p.Estrutura : p.Estrutura;
        var o = new JsonObject { ["tipo"] = p.Tipo, ["origem"] = p.Origem, ["forma"] = p.Forma };
        if (est is not null && p.Tipo != TipoProposta.Conclusao) o["est"] = est;
        if (p.Nova is { } n) o["nova"] = JsonNode.Parse(n.ParaJson());
        if (p.Linhas is { } ls) o["linhas"] = JsonNode.Parse(LinhaNova.ListaParaJson(ls));
        if (p.Falado is { } f) o["falou"] = f;
        var alvo = TextoLinha(l, p.LinhaId) ?? p.AlvoTexto;
        switch (p.Tipo)
        {
            case TipoProposta.Incluir:
                if (p.Destino == "inicio") o["inicio"] = true;
                else if (TextoLinha(l, p.RefLinhaId) is { } r) o[p.Destino == "antes" ? "antesT" : "aposT"] = r;
                if (est is not null && !l.Estruturas.Any(x => !x.Removida && Igual(x.Nome, est))) o["estNova"] = true;
                break;
            case TipoProposta.Trocar:
            case TipoProposta.Tirar:
                o["alvo"] = alvo;
                break;
            case TipoProposta.IncluirEstrutura:
                if (p.PosicaoApos == "inicio") o["pos"] = "inicio";
                else if (NomeEstrutura(l, p.RefEstruturaId) is { } pos) o["pos"] = pos;
                break;
            case TipoProposta.Conclusao:
                o["modo"] = p.Modo == "trocar" ? "trocar" : "acrescentar";
                break;
            case TipoProposta.Mover:
                o["alvo"] = alvo; o["modo"] = p.Destino;
                if (TextoLinha(l, p.RefLinhaId) is { } rm) o["ref"] = rm;
                break;
            case TipoProposta.TrocarPosicao:
                o["alvo"] = alvo; o["com"] = o["comTxt"] = TextoLinha(l, p.RefLinhaId);
                break;
            case TipoProposta.MoverEstrutura:
                o["modo"] = p.Destino;
                if (NomeEstrutura(l, p.RefEstruturaId) is { } re) o["ref"] = re;
                break;
            case TipoProposta.TrocarEstruturas:
                o["com"] = NomeEstrutura(l, p.RefEstruturaId);
                break;
            case TipoProposta.OrdenarEstruturas:
                o["ordem"] = new JsonArray([.. (p.Ordem ?? []).Select(id => NomeEstrutura(l, id)).OfType<string>().Select(x => (JsonNode)x)]);
                break;
        }
        return o;
    }

    /// <summary>
    /// Laudo do banco no formato da tela do protótipo ({ ests: [{ nome, linhas: [{ t, c, v, imp }] }], conclusao, … }),
    /// só o que está no laudo (sem as tiradas), na ordem da tela. É o "L" que o kit usa para numerar, ler e sugerir.
    /// </summary>
    public static JsonObject LaudoParaKit(LaudoEdicao l)
    {
        ArgumentNullException.ThrowIfNull(l);
        JsonNode Linha(LinhaLaudoEdicao x)
        {
            var o = JsonNode.Parse(new LinhaNova(x.Texto, x.Campos, x.Valores).ParaJson())!.AsObject();
            o["imp"] = x.Impressa;
            o["origem"] = x.Tipo == Core.Laudo.TipoLinha.Consideracao ? "consid" : x.ModeloLinhaId is not null ? "modelo" : "frase";
            return o;
        }
        return new JsonObject
        {
            ["laudo"] = l.Id, ["usa"] = l.UsaEstrutura, ["titulo"] = l.Titulo ?? "", ["tecnica"] = l.Tecnica ?? "", ["rodape"] = l.Rodape ?? "",
            ["conclusao"] = l.Conclusao, ["livre"] = l.TextoLivre, ["inicio"] = new JsonArray(), ["antesConc"] = new JsonArray(), ["usadas"] = new JsonArray(),
            ["ests"] = new JsonArray([.. l.Estruturas.Where(e => !e.Removida).Select(e => (JsonNode)new JsonObject
            {
                ["nome"] = e.Nome, ["imp"] = e.Impressa, ["adicional"] = e.Adicional,
                ["linhas"] = new JsonArray([.. e.Linhas.Where(x => !x.Removida).Select(Linha)]),
            })]),
        };
    }

    /// <summary>Estrutura pelo nome (sem acento, sem diferença de maiúsculas), só as que estão no laudo.</summary>
    public static EstruturaLaudoEdicao? Estrutura(LaudoEdicao l, string? nome) =>
        string.IsNullOrWhiteSpace(nome) ? null : l.Estruturas.FirstOrDefault(x => !x.Removida && Igual(x.Nome, nome));

    // ------------------------------------------------------------------ apoio

    private static long IdLinha(EstruturaLaudoEdicao? e, string texto) =>
        e?.Linhas.FirstOrDefault(x => !x.Removida && x.Texto == texto)?.Id ?? throw Sumiu();

    private static string? TextoLinha(LaudoEdicao l, long? id) =>
        id is { } i ? l.Estruturas.SelectMany(e => e.Linhas).FirstOrDefault(x => x.Id == i)?.Texto : null;

    private static string? NomeEstrutura(LaudoEdicao l, long? id) => id is { } i ? l.Estruturas.FirstOrDefault(x => x.Id == i)?.Nome : null;

    private static string Destino(string? modo) => modo is "antes" or "apos" or "inicio" or "fim" ? modo
        : throw new RegraNegocioException("Falta dizer para onde vai (antes ou depois de qual, começo ou fim).");

    private static LinhaNova? Linha(JsonNode? n) => n is JsonObject o ? LinhaNova.DeJson(o.ToJsonString()) : null;

    private static string? Texto(JsonObject k, string campo) => k[campo] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private static bool Logico(JsonObject k, string campo) => k[campo] is JsonValue v && v.TryGetValue<bool>(out var b) && b;

    /// <summary>A mesma regra do MZ.aplicar: conclusão vazia ou "dentro dos limites da normalidade" é trocada, não acrescentada.</summary>
    public static bool ConclusaoNormal(string? c) =>
        string.IsNullOrWhiteSpace(c) || c.Contains("limites da normalidade", StringComparison.OrdinalIgnoreCase)
        || CatalogoRepositorio.SemAcento(c).Contains("ecograficamente norma", StringComparison.OrdinalIgnoreCase);

    private static bool Igual(string? a, string? b) =>
        string.Equals(CatalogoRepositorio.SemAcento(a).Trim(), CatalogoRepositorio.SemAcento(b).Trim(), StringComparison.OrdinalIgnoreCase);

    private static RegraNegocioException Sumiu() =>
        new("O laudo mudou desde a sugestão (a linha ou a estrutura não está mais lá). Peça de novo.");
}
