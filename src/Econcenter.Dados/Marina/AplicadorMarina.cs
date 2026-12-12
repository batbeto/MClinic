using Ordenacao = Biblioteca.Base.Dominio.Ordenacao;
using RegraNegocioException = Econcenter.Core.Dominio.RegraNegocioException;
using Bib = Biblioteca.Base.Dominio;
using Econcenter.Core.Dominio;
using Econcenter.Core.Laudo;
using Econcenter.Dados.Repositorios;

namespace Econcenter.Dados.Marina;

/// <summary>
/// Número na tela → id estável (Esp. técnica §12). As linhas são numeradas em sequência por todas as estruturas
/// (1, 2, 3…), na ordem da tela, sem as tiradas. Mudar de lugar muda o número, nunca o id.
/// </summary>
public static class PosicoesLaudo
{
    public sealed record LinhaNumerada(int Numero, EstruturaLaudoEdicao Estrutura, LinhaLaudoEdicao Linha);

    public static IReadOnlyList<LinhaNumerada> Linhas(LaudoEdicao l)
    {
        var n = 0;
        return [.. l.Estruturas.Where(e => !e.Removida)
                    .SelectMany(e => e.Linhas.Where(x => !x.Removida).Select(x => new LinhaNumerada(++n, e, x)))];
    }

    public static LinhaNumerada? Linha(LaudoEdicao l, int numero) => Linhas(l).FirstOrDefault(x => x.Numero == numero);

    public static EstruturaLaudoEdicao? Estrutura(LaudoEdicao l, int numero) =>
        numero < 1 ? null : l.Estruturas.Where(e => !e.Removida).ElementAtOrDefault(numero - 1);

    public static int? NumeroDaLinha(LaudoEdicao l, long linhaId) => Linhas(l).FirstOrDefault(x => x.Linha.Id == linhaId)?.Numero;
}

/// <summary>
/// Aplica uma sugestão da Marina no laudo em memória (as mesmas regras do MZ.aplicar do protótipo).
/// Não toca no banco: quem grava é o <see cref="MarinaRepositorio"/> (com o LaudoRepositorio.GravarAsync de sempre).
/// Devolve a estrutura que mudou (para tirar a marca de revisada), ou null.
/// </summary>
public static class AplicadorMarina
{
    public static EstruturaLaudoEdicao? Aplicar(LaudoEdicao l, PropostaMarina p)
    {
        ArgumentNullException.ThrowIfNull(l);
        ArgumentNullException.ThrowIfNull(p);
        switch (p.Tipo)
        {
            case TipoProposta.Incluir:
            {
                var e = AcharEstrutura(l, p, criar: true)!;
                var nova = NovaLinha(Exigir(p.Nova), p.FraseId);
                // depois da referência (padrão), antes dela, no começo ou no fim (o "antesT"/"inicio" do protótipo)
                var i = p.RefLinhaId is { } r ? e.Linhas.FindIndex(x => x.Id == r) : -1;
                if (p.Destino == "inicio") e.Linhas.Insert(0, nova);
                else if (i >= 0) e.Linhas.Insert(p.Destino == "antes" ? i : i + 1, nova);
                else e.Linhas.Add(nova);
                return e;
            }
            case TipoProposta.Trocar:
            {
                var (e, x) = AcharLinha(l, p);
                var n = Exigir(p.Nova);
                x.Texto = n.Texto;
                x.Campos = [.. n.Campos ?? []];
                x.Valores = new Dictionary<string, string?>(n.Valores ?? new Dictionary<string, string?>());
                if (p.FraseId is { } f) { x.FraseId = f; x.Tipo = TipoLinha.Frase; }
                else if (x.Tipo == TipoLinha.Frase && x.FraseId is null) x.Tipo = TipoLinha.Manual;
                return e;
            }
            case TipoProposta.Tirar:
            {
                var (e, x) = AcharLinha(l, p);
                x.Removida = true;
                return e;
            }
            case TipoProposta.Normal:
            case TipoProposta.Restaurar:
            {
                var e = AcharEstrutura(l, p, criar: false) ?? throw Sumiu();
                foreach (var x in e.Linhas) x.Removida = true;
                foreach (var n in p.Linhas ?? []) e.Linhas.Add(NovaLinha(n, null, TipoLinha.Frase));
                e.Removida = false;
                return e;
            }
            case TipoProposta.TirarEstrutura:
            {
                var e = AcharEstrutura(l, p, criar: false) ?? throw Sumiu();
                e.Removida = true;
                return null;
            }
            case TipoProposta.IncluirEstrutura:
            {
                var e = new EstruturaLaudoEdicao { Nome = (p.Estrutura ?? "").Trim(), Adicional = true };
                if (e.Nome.Length == 0) throw new RegraNegocioException("Falta o nome da estrutura.");
                if (p.Nova is { } n) e.Linhas.Add(NovaLinha(n, p.FraseId));
                var depois = p.RefEstruturaId is { } r ? l.Estruturas.FindIndex(x => x.Id == r) : -1;
                if (p.PosicaoApos == "inicio") l.Estruturas.Insert(0, e);
                else if (depois >= 0) l.Estruturas.Insert(depois + 1, e);
                else l.Estruturas.Add(e);
                return e;
            }
            case TipoProposta.Conclusao:
            {
                var t = Exigir(p.Nova).Texto.Trim();
                l.Conclusao = p.Modo == "acrescentar" && l.Conclusao.Trim().Length > 0 ? l.Conclusao.TrimEnd() + "\n" + t : t;
                return null;
            }
            case TipoProposta.Mover:
            {
                var (e, x) = AcharLinha(l, p);
                var r = Ordenacao.Mover(e.Linhas, ChaveLinha, x.Id!.Value, Destino(p.Destino, p.RefLinhaId));
                e.Linhas = [.. r.Lista];
                return e;
            }
            case TipoProposta.TrocarPosicao:
            {
                var (e, x) = AcharLinha(l, p);
                if (p.RefLinhaId is not { } com || !e.Linhas.Any(y => y.Id == com && !y.Removida))
                    throw new RegraNegocioException("Só dá para trocar de lugar duas linhas da mesma estrutura.");
                e.Linhas = [.. Ordenacao.Trocar(e.Linhas, ChaveLinha, x.Id!.Value, com).Lista];
                return e;
            }
            case TipoProposta.MoverEstrutura:
            {
                var e = AcharEstrutura(l, p, criar: false) ?? throw Sumiu();
                l.Estruturas = [.. Ordenacao.Mover(l.Estruturas, ChaveEstrutura, ChaveEstrutura(e), Destino(p.Destino, p.RefEstruturaId)).Lista];
                return null;
            }
            case TipoProposta.TrocarEstruturas:
            {
                var e = AcharEstrutura(l, p, criar: false) ?? throw Sumiu();
                if (p.RefEstruturaId is not { } com) throw Sumiu();
                l.Estruturas = [.. Ordenacao.Trocar(l.Estruturas, ChaveEstrutura, ChaveEstrutura(e), com).Lista];
                return null;
            }
            case TipoProposta.OrdenarEstruturas:
                l.Estruturas = [.. Ordenacao.Restaurar(l.Estruturas, ChaveEstrutura, p.Ordem ?? [])];
                return null;
            default:
                throw new RegraNegocioException($"Sugestão de tipo desconhecido: {p.Tipo}.");
        }
    }

    // ---------------------------------------------------------------- apoio

    private static long ChaveLinha(LinhaLaudoEdicao x) => x.Id ?? -1;
    private static long ChaveEstrutura(EstruturaLaudoEdicao e) => e.Id ?? e.Chave;

    private static Bib.Destino<long> Destino(string? destino, long? referencia) => destino switch
    {
        "inicio" => Bib.Destino<long>.Inicio,
        "fim" => Bib.Destino<long>.Fim,
        "antes" when referencia is { } r => Bib.Destino<long>.Antes(r),
        "apos" when referencia is { } r => Bib.Destino<long>.Depois(r),
        _ => throw new RegraNegocioException("Falta dizer para onde vai (antes ou depois de qual, começo ou fim)."),
    };

    private static LinhaNova Exigir(LinhaNova? n) => n ?? throw new RegraNegocioException("A sugestão está sem o texto.");

    private static RegraNegocioException Sumiu() =>
        new("O laudo mudou desde a sugestão (a linha ou a estrutura não está mais lá). Peça de novo.");

    private static LinhaLaudoEdicao NovaLinha(LinhaNova n, long? fraseId, TipoLinha? tipo = null) => new()
    {
        Texto = n.Texto,
        Campos = [.. n.Campos ?? []],
        Valores = new Dictionary<string, string?>(n.Valores ?? new Dictionary<string, string?>()),
        FraseId = fraseId,
        Tipo = tipo ?? (fraseId is null ? TipoLinha.Manual : TipoLinha.Frase),
    };

    private static EstruturaLaudoEdicao? AcharEstrutura(LaudoEdicao l, PropostaMarina p, bool criar)
    {
        var e = p.EstruturaId is { } id
            ? l.Estruturas.FirstOrDefault(x => x.Id == id && !x.Removida)
            : l.Estruturas.FirstOrDefault(x => !x.Removida && Igual(x.Nome, p.Estrutura));
        if (e is not null || !criar) return e;
        if (string.IsNullOrWhiteSpace(p.Estrutura)) throw Sumiu();
        e = new EstruturaLaudoEdicao { Nome = p.Estrutura.Trim(), Adicional = true };
        l.Estruturas.Add(e);
        return e;
    }

    private static (EstruturaLaudoEdicao, LinhaLaudoEdicao) AcharLinha(LaudoEdicao l, PropostaMarina p)
    {
        foreach (var e in l.Estruturas.Where(e => !e.Removida))
            foreach (var x in e.Linhas.Where(x => !x.Removida))
                if (p.LinhaId is { } id ? x.Id == id : (Igual(e.Nome, p.Estrutura) && x.Texto == p.AlvoTexto))
                    return (e, x);
        throw Sumiu();
    }

    private static bool Igual(string? a, string? b) =>
        string.Equals(CatalogoRepositorio.SemAcento(a).Trim(), CatalogoRepositorio.SemAcento(b).Trim(), StringComparison.OrdinalIgnoreCase);
}
