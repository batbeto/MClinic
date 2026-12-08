using System.Text.RegularExpressions;
using Econcenter.Core.Dominio;
using Econcenter.Dados.Marina;
using Econcenter.Dados.Repositorios;

namespace Econcenter.Dados.Impressao;

/// <summary>
/// Estados de uma impressão do laudo (laudo_impressoes, V013), na ordem: preparado → solicitado (pedido à impressora) → enviado
/// (o Windows aceitou) → concluído (alguém confirmou que saiu). Qualquer um pode ir para "falhou". Nunca se diz "impresso"
/// antes de alguém confirmar: "enviado" é só enviado. "na_fila"/"retirado" são do "Imprimir no PC" pedido pelo celular (Parte 10).
/// </summary>
public static class EstadoImpressao
{
    public const string NaFila = "na_fila", Preparado = "preparado", Solicitado = "solicitado", Enviado = "enviado",
                        Concluido = "concluido", Falhou = "falhou", Retirado = "retirado";

    /// <summary>Pode passar de <paramref name="de"/> para <paramref name="para"/>?</summary>
    public static bool PodeIr(string de, string para) => (de, para) switch
    {
        (Concluido or Falhou or Retirado, _) => false,
        (_, Falhou) => true,
        (NaFila, Preparado or Retirado) => true,
        (Preparado, Solicitado) => true,
        (Solicitado, Enviado) => true,
        (Enviado, Concluido) => true,
        _ => false,
    };

    /// <summary>O que a tela mostra (o "impresso" só aparece quando alguém confirmou que saiu).</summary>
    public static string Texto(string estado, string? impressora, string? detalhe) => estado switch
    {
        NaFila => "Na fila do PC, esperando alguém imprimir",
        Preparado => "Preparando a impressão",
        Solicitado => $"Pedido à impressora {impressora}",
        Enviado => $"Enviado para {impressora} — confira se saiu",
        Concluido => impressora is null ? "Concluído" : $"Impresso em {impressora} (confirmado)",
        Falhou => "Não imprimiu" + (string.IsNullOrWhiteSpace(detalhe) ? "" : ": " + detalhe),
        Retirado => "Retirado da fila",
        _ => estado,
    };

    /// <summary>
    /// Nome da impressora para mostrar: nunca o IP ("\\10.0.0.5\HP" → "HP"; "HP em 192.168.0.20" → "HP"; "IP_192.168.0.9" →
    /// "Impressora da rede"). O nome do computador (\\SERVIDOR\HP) fica: "HP (SERVIDOR)".
    /// </summary>
    public static string NomeParaMostrar(string nomeWindows)
    {
        var n = (nomeWindows ?? "").Trim();
        string? servidor = null;
        var unc = Regex.Match(n, @"^\\\\([^\\]+)\\(.+)$");
        if (unc.Success) { servidor = unc.Groups[1].Value; n = unc.Groups[2].Value; }
        if (servidor is not null && Ip.IsMatch(servidor)) servidor = null;
        n = Regex.Replace(n, @"\b(IP_)?" + Ip + @"\b", "").Replace("()", "");
        n = Regex.Replace(n, @"\s+(em|on|no|na)\s*$", "", RegexOptions.IgnoreCase);
        n = Regex.Replace(n, @"[\s\-_:,]+$", "").Trim();
        if (n.Length == 0) n = "Impressora da rede";
        return servidor is null ? n : $"{n} ({servidor})";
    }

    private static readonly Regex Ip = new(@"\d{1,3}(\.\d{1,3}){3}(:\d+)?", RegexOptions.Compiled);
}

/// <summary>Uma impressão do laudo, como a tela mostra.</summary>
public sealed record ImpressaoLaudo(long Id, string Codigo, long LaudoId, string Saida, string? Impressora, string Estado, string? Detalhe,
                                    DateTime Em, string? Quem, int VersaoLinha)
{
    public string Situacao => EstadoImpressao.Texto(Estado, Impressora is null ? null : EstadoImpressao.NomeParaMostrar(Impressora), Detalhe);
    public bool Aberta => Estado is EstadoImpressao.Preparado or EstadoImpressao.Solicitado or EstadoImpressao.Enviado;
}

/// <summary>
/// laudo_impressoes: preparar, mudar de estado (com trava otimista e a ordem certa) e listar. O banco só deixa imprimir laudo
/// confirmado (trigger tg_15_so_confirmado). Quando sai para a impressora, o histórico do laudo ganha o passo "imprimir".
/// </summary>
public static class ImpressaoRepositorio
{
    /// <summary>Começa uma impressão (estado "preparado"). saida: impressora | pdf | celular.</summary>
    public static async Task<long> PrepararAsync(BancoEconcenter banco, long laudoId, string saida, string? impressora, string pedidoEm = "pc", CancellationToken ct = default)
    {
        if (saida == "impressora" && string.IsNullOrWhiteSpace(impressora)) throw new RegraNegocioException("Escolha a impressora.");
        await using var con = await banco.AbrirAsync(ct);
        try
        {
            return (await Sql.ScalarAsync<long?>(con, null, """
                INSERT INTO econ.laudo_impressoes (laudo_id, saida, pedido_em, impressora, estado) VALUES (@l, @s, @p, @i, 'preparado') RETURNING id
                """, ct, ("l", laudoId), ("s", saida), ("p", pedidoEm), ("i", Sql.Nulo(impressora))))!.Value;
        }
        catch (Npgsql.PostgresException e) when (e.SqlState == "23514")
        {
            throw new RegraNegocioException(e.MessageText.Contains("confirmar", StringComparison.OrdinalIgnoreCase)
                ? "Confirme o exame (laudo pronto) antes de imprimir." : e.MessageText);
        }
    }

    /// <summary>Muda o estado (preparado → solicitado → enviado → concluído; ou falhou). Ordem errada → regra; versão velha → conflito.</summary>
    public static async Task<int> MudarAsync(BancoEconcenter banco, long id, int versaoVista, string estado, string? detalhe, QuemPediu quem, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        string? de = null, impressora = null, saida = null;
        long laudoId = 0;
        await using (var c = Sql.Cmd(con, tx, "SELECT estado, impressora, saida, laudo_id FROM econ.laudo_impressoes WHERE id = @id FOR UPDATE", ("id", id)))
        await using (var r = await c.ExecuteReaderAsync(ct))
            if (await r.ReadAsync(ct)) (de, impressora, saida, laudoId) = (r.GetString(0), r.Texto(1), r.GetString(2), r.GetInt64(3));
        if (de is null) throw new RegraNegocioException("Impressão não encontrada.");
        if (!EstadoImpressao.PodeIr(de, estado))
            throw new RegraNegocioException($"A impressão já está \"{EstadoImpressao.Texto(de, impressora, null)}\"; não dá para voltar.");
        var v = await Sql.ScalarAsync<int?>(con, tx, """
            UPDATE econ.laudo_impressoes SET estado = @e, detalhe = coalesce(@d, detalhe) WHERE id = @id AND versao_linha = @v RETURNING versao_linha
            """, ct, ("e", estado), ("d", Sql.Nulo(detalhe)), ("id", id), ("v", versaoVista)) ?? throw new ConflitoEdicaoException("laudo_impressoes", id);
        if (saida == "impressora" && estado == EstadoImpressao.Enviado)
            await Sql.ExecAsync(con, tx, """
                INSERT INTO econ.marina_historico (laudo_id, acao, texto, onde, forma) VALUES (@l, 'imprimir', @t, @o, @f)
                """, ct, ("l", laudoId), ("t", "Enviado para " + EstadoImpressao.NomeParaMostrar(impressora ?? "")), ("o", quem.Onde), ("f", quem.Forma));
        await tx.CommitAsync(ct);
        return v;
    }

    /// <summary>As impressões do laudo, mais nova primeiro.</summary>
    public static async Task<List<ImpressaoLaudo>> DoLaudoAsync(BancoEconcenter banco, long laudoId, int maximo = 10, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        var lista = new List<ImpressaoLaudo>();
        await using var c = Sql.Cmd(con, """
            SELECT i.id, i.codigo, i.laudo_id, i.saida, i.impressora, i.estado, i.detalhe, i.atualizado_em, u.nome, i.versao_linha
              FROM econ.laudo_impressoes i LEFT JOIN econ.usuarios u ON u.id = coalesce(i.atualizado_por, i.criado_por)
             WHERE i.laudo_id = @l AND i.ativo
             ORDER BY i.id DESC LIMIT @m
            """, ("l", laudoId), ("m", maximo));
        await using var r = await c.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            lista.Add(new ImpressaoLaudo(r.GetInt64(0), r.GetString(1), r.GetInt64(2), r.GetString(3), r.Texto(4), r.GetString(5), r.Texto(6),
                                         r.GetDateTime(7), r.Texto(8), r.GetInt32(9)));
        return lista;
    }
}
