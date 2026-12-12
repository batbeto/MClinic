using Econcenter.Core.Laudo;
using Econcenter.Dados.Repositorios;

namespace Econcenter.Dados.Marina;

/// <summary>Onde o cartão amarelo aparece na tela Laudos.</summary>
public enum LugarCartao { Linha, Estrutura, Conclusao, Geral }

/// <summary>
/// Um cartão amarelo (sugestão da Marina esperando a Doutora), como o itemProp do protótipo: o número da linha que muda
/// (ou o próximo número livre, se cria texto novo), o que vai mudar, o texto, de onde veio e o que dá para fazer.
/// </summary>
public sealed record CartaoSugestao(
    PropostaMarina Proposta, int Numero, string Descricao, string Texto, string Origem,
    LugarCartao Lugar, long? EstruturaId, long? LinhaId, bool PodeEditar, bool PodeEnsinar)
{
    public string Rotulo => "Linha " + Numero;
}

/// <summary>O que a tela Laudos mostra da Marina para um laudo: números, cartões, linhas riscadas e a contagem.</summary>
public sealed class TelaSugestoes
{
    public static readonly TelaSugestoes Vazia = new([], new Dictionary<long, int>(), new Dictionary<long, int>(), new HashSet<long>(), new HashSet<long>());

    public TelaSugestoes(IReadOnlyList<CartaoSugestao> cartoes, IReadOnlyDictionary<long, int> numeroLinha, IReadOnlyDictionary<long, int> numeroEstrutura,
                         IReadOnlySet<long> riscadas, IReadOnlySet<long> estruturasQueSaem)
    {
        Cartoes = cartoes;
        NumeroLinha = numeroLinha;
        NumeroEstrutura = numeroEstrutura;
        Riscadas = riscadas;
        EstruturasQueSaem = estruturasQueSaem;
    }

    public IReadOnlyList<CartaoSugestao> Cartoes { get; }
    /// <summary>Número da linha na tela (1, 2, 3… por todo o laudo). Só na tela; nunca no texto, no PDF nem no texto_final.</summary>
    public IReadOnlyDictionary<long, int> NumeroLinha { get; }
    public IReadOnlyDictionary<long, int> NumeroEstrutura { get; }
    /// <summary>Linhas que vão sair ou ser trocadas se a Doutora confirmar (aparecem riscadas).</summary>
    public IReadOnlySet<long> Riscadas { get; }
    public IReadOnlySet<long> EstruturasQueSaem { get; }
    public int Pendentes => Cartoes.Count;

    public int? Linha(long? id) => id is { } i && NumeroLinha.TryGetValue(i, out var n) ? n : null;
    public int? Estrutura(long? id) => id is { } i && NumeroEstrutura.TryGetValue(i, out var n) ? n : null;
    public IEnumerable<CartaoSugestao> DaLinha(long? linhaId) => Cartoes.Where(c => c.Lugar == LugarCartao.Linha && c.LinhaId == linhaId);
    public IEnumerable<CartaoSugestao> DaEstrutura(long? estruturaId) => Cartoes.Where(c => c.Lugar == LugarCartao.Estrutura && c.EstruturaId == estruturaId);
    public IEnumerable<CartaoSugestao> DaConclusao => Cartoes.Where(c => c.Lugar == LugarCartao.Conclusao);
    public IEnumerable<CartaoSugestao> Gerais => Cartoes.Where(c => c.Lugar == LugarCartao.Geral);
}

/// <summary>
/// Monta a <see cref="TelaSugestoes"/> a partir do laudo e das sugestões pendentes (mesmas regras do kit: numerosSugestoes,
/// descrever, textoProp). Não toca no banco: a tela lê e decide pelo <see cref="MarinaRepositorio"/>.
/// </summary>
public static class TelaMarina
{
    public static TelaSugestoes Montar(LaudoEdicao l, IReadOnlyList<PropostaMarina> pendentes)
    {
        ArgumentNullException.ThrowIfNull(l);
        ArgumentNullException.ThrowIfNull(pendentes);
        var linhas = PosicoesLaudo.Linhas(l);
        var numL = linhas.Where(x => x.Linha.Id is not null).ToDictionary(x => x.Linha.Id!.Value, x => x.Numero);
        var ests = l.Estruturas.Where(e => !e.Removida).ToList();
        var numE = new Dictionary<long, int>();
        for (var i = 0; i < ests.Count; i++) if (ests[i].Id is { } id) numE[id] = i + 1;

        var prox = linhas.Count;
        var cartoes = new List<CartaoSugestao>();
        var riscadas = new HashSet<long>();
        var saem = new HashSet<long>();
        foreach (var p in pendentes.OrderBy(x => x.Id))
        {
            var e = Estrutura(l, p);
            var naLinha = p.Tipo is TipoProposta.Trocar or TipoProposta.Tirar or TipoProposta.Mover or TipoProposta.TrocarPosicao;
            var numero = naLinha && p.LinhaId is { } li && numL.TryGetValue(li, out var nl) ? nl : ++prox;
            if (p.Tipo is TipoProposta.Trocar or TipoProposta.Tirar && p.LinhaId is { } r) riscadas.Add(r);
            if (p.Tipo == TipoProposta.TirarEstrutura && e?.Id is { } s) saem.Add(s);

            var (lugar, linhaDoCartao) = p.Tipo switch
            {
                _ when naLinha && p.LinhaId is not null && numL.ContainsKey(p.LinhaId.Value) => (LugarCartao.Linha, p.LinhaId),
                TipoProposta.Incluir when p.RefLinhaId is { } rl && numL.ContainsKey(rl) => (LugarCartao.Linha, (long?)rl),
                TipoProposta.Conclusao => (LugarCartao.Conclusao, null),
                TipoProposta.IncluirEstrutura or TipoProposta.OrdenarEstruturas => (LugarCartao.Geral, null),
                _ when e?.Id is not null => (LugarCartao.Estrutura, null),
                _ => (LugarCartao.Geral, (long?)null),
            };
            // texto novo (ditado com "escreve"): dá para confirmar e já guardar como palavra-chave da estrutura
            var ensinar = p.TextoNovo && p.Nova is not null && (p.Tipo is TipoProposta.Incluir or TipoProposta.Trocar) && e?.EstruturaId is not null;
            cartoes.Add(new CartaoSugestao(p, numero, Descrever(p, l, numL), Texto(p, l), Origem(p), lugar, e?.Id, linhaDoCartao,
                                           PodeEditar: p.Nova is not null, PodeEnsinar: ensinar));
        }
        return new TelaSugestoes(cartoes, numL, numE, riscadas, saem);
    }

    /// <summary>Linhas que entraram ou mudaram de texto/valor entre duas leituras do laudo (ficam verdes por ~12 s).</summary>
    public static HashSet<long> LinhasQueMudaram(LaudoEdicao antes, LaudoEdicao depois)
    {
        ArgumentNullException.ThrowIfNull(antes);
        ArgumentNullException.ThrowIfNull(depois);
        var velhas = antes.Estruturas.Where(e => !e.Removida).SelectMany(e => e.Linhas.Where(x => !x.Removida && x.Id is not null))
                          .ToDictionary(x => x.Id!.Value, Assinatura);
        return [.. depois.Estruturas.Where(e => !e.Removida).SelectMany(e => e.Linhas.Where(x => !x.Removida && x.Id is not null))
                         .Where(x => !velhas.TryGetValue(x.Id!.Value, out var a) || a != Assinatura(x)).Select(x => x.Id!.Value)];

        static string Assinatura(LinhaLaudoEdicao x) => x.Texto + "\u0001" + string.Join("\u0002", x.Valores.OrderBy(v => v.Key).Select(v => v.Key + "=" + v.Value));
    }

    /// <summary>
    /// Como a estrutura está agora (linhas, valores, o que sai na folha e a ordem). Guardada ao marcar "revisada": se mudar,
    /// a marca cai (<see cref="MarinaRepositorio.ConferirRevisadasAsync"/>).
    /// </summary>
    public static string Assinatura(EstruturaLaudoEdicao e)
    {
        ArgumentNullException.ThrowIfNull(e);
        return (e.Impressa ? "1" : "0") + "\u0003" + string.Join("\u0003", e.Linhas.Where(x => !x.Removida).Select(x =>
            x.Texto + "\u0001" + (x.Impressa ? "1" : "0") + "\u0001" + string.Join("\u0002", x.Valores.OrderBy(v => v.Key, StringComparer.Ordinal).Select(v => v.Key + "=" + v.Value))));
    }

    // ------------------------------------------------------------------ textos do cartão (iguais ao kit)

    public static string Origem(PropostaMarina p) =>
        (p.Origem switch { "celular" => "pelo celular", "agenda" => "pela Agenda", _ => "no PC" })
        + (p.Forma switch { "voz" => " · por voz", "clique" => " · pelo botão", _ => " · digitada" });

    public static string Texto(PropostaMarina p, LaudoEdicao l) => p.Tipo switch
    {
        TipoProposta.Tirar or TipoProposta.Mover => Preencher(LinhaPorId(l, p.LinhaId)) ?? Simples(p.AlvoTexto),
        TipoProposta.TrocarPosicao => (Preencher(LinhaPorId(l, p.LinhaId)) ?? "") + " ⇄ " + (Preencher(LinhaPorId(l, p.RefLinhaId)) ?? ""),
        TipoProposta.Normal or TipoProposta.Restaurar => string.Join(" ", (p.Linhas ?? []).Select(Preencher)),
        TipoProposta.TirarEstrutura => "(a estrutura sai do laudo)",
        TipoProposta.IncluirEstrutura when p.Nova is null => "(campo vazio para a descrição)",
        TipoProposta.MoverEstrutura or TipoProposta.TrocarEstruturas => p.Estrutura ?? "",
        TipoProposta.OrdenarEstruturas => string.Join(", ", (p.Ordem ?? []).Select(id => l.Estruturas.FirstOrDefault(e => e.Id == id)?.Nome).OfType<string>()),
        _ => p.Nova is { } n ? Preencher(n) : "",
    };

    private static string Descrever(PropostaMarina p, LaudoEdicao l, Dictionary<long, int> numL)
    {
        string? Linha(long? id) => id is { } i && numL.TryGetValue(i, out var n) ? "linha " + n : null;
        string? Est(long? id) => l.Estruturas.FirstOrDefault(e => e.Id == id)?.Nome;
        var nome = p.Estrutura ?? Est(p.EstruturaId) ?? "";
        var nova = Estrutura(l, p) is null;
        // refTxt: "da linha 3" ou "de Fígado"
        string Destino(string? refTxt) => p.Destino switch
        {
            "inicio" => " para o começo",
            "fim" => " para o fim",
            "antes" => " para antes " + refTxt,
            _ => " para depois " + refTxt,
        };
        return p.Tipo switch
        {
            TipoProposta.Incluir when nova => $"Incluir a estrutura {nome} com:",
            TipoProposta.Incluir => $"Incluir em {nome}" + (p.Destino == "inicio" ? " (no começo):" : Linha(p.RefLinhaId) is { } r ? (p.Destino == "antes" ? $" (antes da {r}):" : $" (depois da {r}):") : ":"),
            TipoProposta.Trocar => "Trocar por:",
            TipoProposta.Tirar => "Tirar esta linha",
            TipoProposta.TirarEstrutura => $"Tirar a estrutura {nome} do laudo",
            TipoProposta.Normal => $"{nome} volta ao texto normal do modelo:",
            TipoProposta.IncluirEstrutura => $"Incluir a estrutura {nome}" + (p.PosicaoApos == "inicio" ? " no começo" : Est(p.RefEstruturaId) is { } d ? $" depois de {d}" : " no fim do laudo"),
            TipoProposta.Restaurar => $"{nome} volta a como estava antes:",
            TipoProposta.Mover => "Mudar de lugar" + Destino("da " + Linha(p.RefLinhaId)) + ":",
            TipoProposta.TrocarPosicao => $"Trocar de lugar com a {Linha(p.RefLinhaId) ?? "outra linha"}:",
            TipoProposta.MoverEstrutura => $"Mudar {nome} de lugar" + Destino("de " + Est(p.RefEstruturaId)),
            TipoProposta.TrocarEstruturas => $"Trocar {nome} de lugar com {Est(p.RefEstruturaId)}",
            TipoProposta.OrdenarEstruturas => "As estruturas voltam à ordem de antes:",
            TipoProposta.Conclusao => p.Modo == "trocar" ? "Conclusão passa a ser:" : "Acrescentar na conclusão:",
            _ => p.Tipo,
        };
    }

    private static EstruturaLaudoEdicao? Estrutura(LaudoEdicao l, PropostaMarina p) =>
        p.EstruturaId is { } id ? l.Estruturas.FirstOrDefault(e => e.Id == id && !e.Removida) : TradutorKit.Estrutura(l, p.Estrutura);

    private static LinhaLaudoEdicao? LinhaPorId(LaudoEdicao l, long? id) =>
        id is { } i ? l.Estruturas.SelectMany(e => e.Linhas).FirstOrDefault(x => x.Id == i) : null;

    private static string? Preencher(LinhaLaudoEdicao? x) => x is null ? null : Preencher(new LinhaNova(x.Texto, x.Campos, x.Valores));

    private static string Preencher(LinhaNova n) =>
        TextoLaudo.Preencher(n.Texto, n.Campos ?? [], n.Valores ?? new Dictionary<string, string?>()).Replace(TextoLaudo.Vazio, "___");

    private static string Simples(string? t) => System.Text.RegularExpressions.Regex.Replace(t ?? "", @"\{c\d+\}", "___");
}
