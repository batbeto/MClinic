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
