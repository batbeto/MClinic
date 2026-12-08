namespace Biblioteca.Base.Dominio;

/// <summary>Para onde vai o item: antes/depois de outro, começo, fim ou andar N casas (positivo desce).</summary>
public enum ModoDestino { Antes, Depois, Inicio, Fim, Andar }

/// <summary>
/// Destino guardado em relação a outro item ("depois do id 9"), não como número de posição:
/// continua certo se a lista mudar antes de a pessoa confirmar.
/// </summary>
public readonly record struct Destino<TChave>(ModoDestino Modo, TChave? Referencia = default, int Passos = 0)
{
    public static Destino<TChave> Antes(TChave referencia) => new(ModoDestino.Antes, referencia);
    public static Destino<TChave> Depois(TChave referencia) => new(ModoDestino.Depois, referencia);
    public static Destino<TChave> Inicio => new(ModoDestino.Inicio);
    public static Destino<TChave> Fim => new(ModoDestino.Fim);
    /// <summary>Positivo desce, negativo sobe; para na ponta da lista.</summary>
    public static Destino<TChave> Andar(int passos) => new(ModoDestino.Andar, default, passos);
}

/// <summary>Lista nova, a ordem anterior (para desfazer) e se algo mudou.</summary>
public sealed record ResultadoOrdem<T, TChave>(IReadOnlyList<T> Lista, IReadOnlyList<TChave> Antes, bool Mudou);

/// <summary>
/// Mudar itens de lugar (linhas de um documento, itens de um pedido, seções) sem tocar no conteúdo.
/// Mover só muda a POSIÇÃO: o item continua o mesmo objeto, com o mesmo id. Nada é copiado.
/// Toda operação devolve uma lista nova e a ordem anterior. Para gravar no banco, use
/// <see cref="OrdensQueMudaram{T, TChave}"/> e atualize só essas linhas (com trava otimista).
/// Exemplo: <c>var r = Ordenacao.Mover(linhas, l =&gt; l.Id, 7, Destino&lt;long&gt;.Depois(9));</c>
/// Origem: Econcenter/Marina (ordenar linhas e estruturas do laudo, 08/12/2026). Par em JS: js/ordenacao.js.
/// Limites: chaves repetidas na lista não são suportadas (use o id estável, nunca o texto).
/// </summary>
public static class Ordenacao
{
    public static ResultadoOrdem<T, TChave> Mover<T, TChave>(IReadOnlyList<T> lista, Func<T, TChave> chave, TChave alvo, Destino<TChave> destino)
        where TChave : notnull
    {
        ArgumentNullException.ThrowIfNull(lista);
        ArgumentNullException.ThrowIfNull(chave);
        var antes = lista.Select(chave).ToList();
        var i = Indice(lista, chave, alvo);
        if (i < 0) return new(lista.ToList(), antes, false);
        var nova = lista.ToList();
        var item = nova[i];
        nova.RemoveAt(i);
        int j;
        switch (destino.Modo)
        {
            case ModoDestino.Andar: j = Math.Clamp(i + destino.Passos, 0, nova.Count); break;
            case ModoDestino.Inicio: j = 0; break;
            case ModoDestino.Fim: j = nova.Count; break;
            default:
                if (destino.Referencia is null) return new(lista.ToList(), antes, false);
                j = Indice(nova, chave, destino.Referencia);
                if (j < 0) return new(lista.ToList(), antes, false);   // a referência sumiu: não mexe
                if (destino.Modo == ModoDestino.Depois) j++;
                break;
        }
        nova.Insert(j, item);
        return new(nova, antes, !nova.Select(chave).SequenceEqual(antes));
    }

    public static ResultadoOrdem<T, TChave> Trocar<T, TChave>(IReadOnlyList<T> lista, Func<T, TChave> chave, TChave a, TChave b)
        where TChave : notnull
    {
        ArgumentNullException.ThrowIfNull(lista);
        ArgumentNullException.ThrowIfNull(chave);
        var antes = lista.Select(chave).ToList();
        var nova = lista.ToList();
        int i = Indice(nova, chave, a), j = Indice(nova, chave, b);
        if (i < 0 || j < 0 || i == j) return new(nova, antes, false);
        (nova[i], nova[j]) = (nova[j], nova[i]);
        return new(nova, antes, true);
    }

    /// <summary>Volta à ordem guardada (desfazer). Itens que não estavam nela ficam no fim, na ordem atual.</summary>
    public static IReadOnlyList<T> Restaurar<T, TChave>(IReadOnlyList<T> lista, Func<T, TChave> chave, IReadOnlyList<TChave> ordemAntes)
        where TChave : notnull
    {
        ArgumentNullException.ThrowIfNull(lista);
        ArgumentNullException.ThrowIfNull(ordemAntes);
        var pos = new Dictionary<TChave, int>();
        for (var n = 0; n < ordemAntes.Count; n++) pos.TryAdd(ordemAntes[n], n);
        return lista.Select((x, n) => (x, n))
            .OrderBy(p => pos.TryGetValue(chave(p.x), out var k) ? k : int.MaxValue)
            .ThenBy(p => p.n)
            .Select(p => p.x)
            .ToList();
    }

    /// <summary>
    /// Para gravar: a nova posição (primeira, primeira+1, …) de cada item cuja coluna "ordem" mudou.
    /// Atualize só esses ids, com <c>WHERE id = @id AND versao_linha = @versao</c>.
    /// </summary>
    public static IReadOnlyDictionary<TChave, int> OrdensQueMudaram<T, TChave>(IReadOnlyList<T> novaLista, Func<T, TChave> chave, Func<T, int> ordemAtual, int primeira = 0)
        where TChave : notnull
    {
        ArgumentNullException.ThrowIfNull(novaLista);
        var mudou = new Dictionary<TChave, int>();
        for (var n = 0; n < novaLista.Count; n++)
            if (ordemAtual(novaLista[n]) != primeira + n) mudou[chave(novaLista[n])] = primeira + n;
        return mudou;
    }

    static int Indice<T, TChave>(IReadOnlyList<T> lista, Func<T, TChave> chave, TChave alvo) where TChave : notnull
    {
        var cmp = EqualityComparer<TChave>.Default;
        for (var n = 0; n < lista.Count; n++) if (cmp.Equals(chave(lista[n]), alvo)) return n;
        return -1;
    }
}
