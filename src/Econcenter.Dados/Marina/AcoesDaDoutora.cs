using Econcenter.Core.Dominio;
using Econcenter.Core.Laudo;
using Econcenter.Dados.Repositorios;

namespace Econcenter.Dados.Marina;

/// <summary>
/// Botões da Doutora na tela Laudos (Parte 05, como o editarManual do protótipo): + ✎ × nas linhas, + e + Estrutura nas
/// estruturas, + e ✎ na conclusão. Cada botão vira uma <see cref="PropostaMarina"/> que entra <b>direto</b>
/// (<see cref="MarinaRepositorio.AplicarDiretoAsync"/>: sem amarelo, histórico com forma "clique" e a foto de antes; "desfazer" volta).
/// Só monta a proposta — não toca no banco nem no laudo.
/// </summary>
public static class AcoesDaDoutora
{
    private const string Botao = "(botão)";

    /// <summary>"+" numa linha: entra uma linha logo depois dela.</summary>
    public static PropostaMarina IncluirDepois(LaudoEdicao l, EstruturaLaudoEdicao e, LinhaLaudoEdicao depoisDe, LinhaNova nova, long? fraseId = null) =>
        Base(l, TipoProposta.Incluir, e) with { RefLinhaId = Id(depoisDe), Destino = "apos", Nova = nova, FraseId = fraseId, TextoNovo = fraseId is null };

    /// <summary>"+" no cabeçalho da estrutura: entra uma linha no fim dela.</summary>
    public static PropostaMarina IncluirNoFim(LaudoEdicao l, EstruturaLaudoEdicao e, LinhaNova nova, long? fraseId = null) =>
        Base(l, TipoProposta.Incluir, e) with { Destino = "fim", Nova = nova, FraseId = fraseId, TextoNovo = fraseId is null };

    /// <summary>"✎" numa linha: o texto (ou a frase escolhida na pesquisa) troca o dessa linha.</summary>
    public static PropostaMarina Editar(LaudoEdicao l, EstruturaLaudoEdicao e, LinhaLaudoEdicao linha, LinhaNova nova, long? fraseId = null) =>
        Base(l, TipoProposta.Trocar, e) with { LinhaId = Id(linha), AlvoTexto = linha.Texto, Nova = nova, FraseId = fraseId, TextoNovo = fraseId is null };

    /// <summary>"×" numa linha: a linha sai (fica no banco como removida; "desfazer" volta).</summary>
    public static PropostaMarina Tirar(LaudoEdicao l, EstruturaLaudoEdicao e, LinhaLaudoEdicao linha) =>
        Base(l, TipoProposta.Tirar, e) with { LinhaId = Id(linha), AlvoTexto = linha.Texto };

    /// <summary>"+ Estrutura": depois de outra estrutura, ou no começo do laudo ("+" do topo).</summary>
    public static PropostaMarina IncluirEstrutura(LaudoEdicao l, string nome, EstruturaLaudoEdicao? depoisDe)
    {
        ArgumentNullException.ThrowIfNull(l);
        var n = (nome ?? "").Trim().TrimEnd('.');
        if (n.Length == 0) throw new RegraNegocioException("Escreva ou escolha o nome da estrutura.");
        if (TradutorKit.Estrutura(l, n) is not null) throw new RegraNegocioException($"{n} já está no laudo.");
        return new PropostaMarina
        {
            LaudoId = l.Id, Origem = "pc", Forma = "clique", Falado = Botao, Tipo = TipoProposta.IncluirEstrutura, Estrutura = n,
            RefEstruturaId = depoisDe?.Id, PosicaoApos = depoisDe is null ? "inicio" : null,
        };
    }

    /// <summary>"+" (acrescentar) ou "✎" (editar = trocar o texto todo) na conclusão.</summary>
    public static PropostaMarina Conclusao(LaudoEdicao l, string texto, bool editar)
    {
        ArgumentNullException.ThrowIfNull(l);
        var t = (texto ?? "").Trim();
        if (t.Length == 0) throw new RegraNegocioException("Escreva o texto da conclusão.");
        return new PropostaMarina
        {
            LaudoId = l.Id, Origem = "pc", Forma = "clique", Falado = Botao, Tipo = TipoProposta.Conclusao, Nova = new LinhaNova(t),
            Modo = editar || TradutorKit.ConclusaoNormal(l.Conclusao) ? "trocar" : "acrescentar",
        };
    }

    // ------------------------------------------------------------------ mudar de lugar (Parte 05b)

    /// <summary>
    /// ↑ ↓ numa linha: anda uma casa (delta −1/+1) dentro da mesma estrutura, a partir de onde está agora. Na ponta devolve null
    /// (não faz nada). O destino fica relativo a outra linha ("depois da X" ou "no começo"), nunca um número; o id, o texto, os
    /// valores e o histórico da linha não mudam — só a ordem.
    /// </summary>
    public static PropostaMarina? AndarLinha(LaudoEdicao l, EstruturaLaudoEdicao e, LinhaLaudoEdicao linha, int delta)
    {
        ArgumentNullException.ThrowIfNull(e);
        var lista = e.Linhas.Where(x => !x.Removida).ToList();
        var (k0, k) = Passo(lista.IndexOf(linha), delta, lista.Count);
        if (k == k0) return null;
        var sem = lista.Where(x => x != linha).ToList();
        return Base(l, TipoProposta.Mover, e) with
        {
            LinhaId = Id(linha), AlvoTexto = linha.Texto,
            Destino = k == 0 ? "inicio" : "apos", RefLinhaId = k == 0 ? null : Id(sem[k - 1]),
        };
    }

    /// <summary>↑ ↓ numa estrutura: anda uma casa no laudo; as linhas (e as sugestões delas) vão junto. Na ponta devolve null.</summary>
    public static PropostaMarina? AndarEstrutura(LaudoEdicao l, EstruturaLaudoEdicao e, int delta)
    {
        ArgumentNullException.ThrowIfNull(l);
        var lista = l.Estruturas.Where(x => !x.Removida).ToList();
        var (k0, k) = Passo(lista.IndexOf(e), delta, lista.Count);
        if (k == k0) return null;
        var sem = lista.Where(x => x != e).ToList();
        return Base(l, TipoProposta.MoverEstrutura, e) with
        {
            Destino = k == 0 ? "inicio" : "apos",
            RefEstruturaId = k == 0 ? null : sem[k - 1].Id ?? throw Salve(),
        };
    }

    /// <summary>Trocar duas linhas de lugar. Só dentro da mesma estrutura: para levar a outra, é preciso perguntar antes.</summary>
    public static PropostaMarina TrocarLinhas(LaudoEdicao l, EstruturaLaudoEdicao e, LinhaLaudoEdicao a, LinhaLaudoEdicao b)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (!e.Linhas.Contains(a) || !e.Linhas.Contains(b))
            throw new RegraNegocioException("As duas linhas precisam ser da mesma estrutura. Para levar uma linha a outra estrutura, confirme antes com a Doutora.");
        return Base(l, TipoProposta.TrocarPosicao, e) with { LinhaId = Id(a), AlvoTexto = a.Texto, RefLinhaId = Id(b) };
    }

    /// <summary>
    /// A Doutora mudou de lugar pelo botão: as sugestões amarelas de lugar do <b>mesmo</b> item (linha ou estrutura) saem — ela já decidiu.
    /// </summary>
    public static bool BotaoSubstitui(PropostaMarina pendente, PropostaMarina botao)
    {
        ArgumentNullException.ThrowIfNull(pendente);
        ArgumentNullException.ThrowIfNull(botao);
        static bool DeLinha(string t) => t is TipoProposta.Mover or TipoProposta.TrocarPosicao;
        static bool DeEstrutura(string t) => t is TipoProposta.MoverEstrutura or TipoProposta.TrocarEstruturas;
        return (DeLinha(pendente.Tipo) && DeLinha(botao.Tipo) && pendente.LinhaId is not null && pendente.LinhaId == botao.LinhaId)
            || (DeEstrutura(pendente.Tipo) && DeEstrutura(botao.Tipo) && pendente.EstruturaId is not null && pendente.EstruturaId == botao.EstruturaId);
    }

    private static (int K0, int K) Passo(int k0, int delta, int total) =>
        k0 < 0 ? throw new RegraNegocioException("O laudo mudou; recarregue e tente de novo.") : (k0, Math.Clamp(k0 + delta, 0, total - 1));

    /// <summary>Frase do banco como linha nova: com os campos de valor; as escolhas já vêm no padrão, o resto fica vazio ("—").</summary>
    public static LinhaNova DaFrase(string texto, IReadOnlyList<CampoLaudo> campos) =>
        new(texto, [.. campos], campos.Where(c => c.Tipo == TipoCampo.Escolha && (c.Padrao ?? c.Opcoes.FirstOrDefault()) is not null)
                                      .ToDictionary(c => c.Chave, c => (string?)(c.Padrao ?? c.Opcoes[0])));

    /// <summary>Texto digitado na caixa: sem campos (os espaços repetidos saem).</summary>
    public static LinhaNova Digitado(string texto)
    {
        var t = System.Text.RegularExpressions.Regex.Replace(texto ?? "", @"\s+", " ").Trim();
        return t.Length == 0 ? throw new RegraNegocioException("Escreva o texto ou escolha uma frase da pesquisa.") : new LinhaNova(t);
    }

    private static PropostaMarina Base(LaudoEdicao l, string tipo, EstruturaLaudoEdicao e)
    {
        ArgumentNullException.ThrowIfNull(l);
        ArgumentNullException.ThrowIfNull(e);
        return new PropostaMarina
        {
            LaudoId = l.Id, Origem = "pc", Forma = "clique", Falado = Botao, Tipo = tipo,
            Estrutura = e.Nome, EstruturaId = e.Id ?? throw Salve(),
        };
    }

    private static long Id(LinhaLaudoEdicao x) => x.Id ?? throw Salve();

    private static RegraNegocioException Salve() => new("Espere o laudo salvar (um segundo) e tente de novo.");
}
