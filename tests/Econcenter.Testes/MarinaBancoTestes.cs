using Econcenter.Dados;
using Npgsql;

namespace Econcenter.Testes;

/// <summary>
/// V013 (Marina) conferida no PostgreSQL, como econcenter_app: sugestões provisórias com ids estáveis e mudança de lugar,
/// histórico imutável, fila de impressão do PC, nada se apaga e IDs a partir de 0.
/// Docs: docs/marina/ESPECIFICACAO-TECNICA.md §11, §12, §13 e §19; docs/plano/PARTE-01-banco.md.
/// </summary>
[Collection("banco")]
public class MarinaBancoTestes
{
    private static BancoEconcenter B => BancoTeste.Banco;

    private static async Task<object?> Executar(string sql, params (string, object?)[] p)
    {
        await using var con = await B.AbrirAsync();
        await using var c = new NpgsqlCommand(sql, con);
        foreach (var (n, v) in p) c.Parameters.AddWithValue(n, v ?? DBNull.Value);
        var r = await c.ExecuteScalarAsync();
        return r is DBNull ? null : r;
    }

    private static async Task<long> Longo(string sql, params (string, object?)[] p) => Convert.ToInt64(await Executar(sql, p));

    /// <summary>Laudo novo (rascunho) com a estrutura Fígado e três linhas. Devolve (laudo, estrutura, linhas).</summary>
    private static async Task<(long Laudo, long Estrutura, long[] Linhas)> NovoLaudoAsync()
    {
        var paciente = await Longo("INSERT INTO econ.pacientes (nome) VALUES (@n) RETURNING id", ("n", "Marina V013 " + Guid.NewGuid().ToString("N")[..8]));
        var atend = await Longo("INSERT INTO econ.atendimentos (paciente_id, data_hora) VALUES (@p, now()) RETURNING id", ("p", paciente));
        var item = await Longo("INSERT INTO econ.atendimento_exames (atendimento_id, numero, exame_id) VALUES (@a, 1, (SELECT min(id) FROM econ.exames WHERE ativo)) RETURNING id", ("a", atend));
        var laudo = await Longo("INSERT INTO econ.laudos (atendimento_exame_id) VALUES (@i) RETURNING id", ("i", item));
        var est = await Longo("INSERT INTO econ.laudo_estruturas (laudo_id, nome, ordem) VALUES (@l, 'Fígado', 0) RETURNING id", ("l", laudo));
        var linhas = new long[3];
        for (var i = 0; i < 3; i++)
            linhas[i] = await Longo("INSERT INTO econ.laudo_linhas (laudo_id, laudo_estrutura_id, texto_modelo, ordem) VALUES (@l, @e, @t, @o) RETURNING id",
                ("l", laudo), ("e", est), ("t", "Linha " + i), ("o", i));
        return (laudo, est, linhas);
    }

    private static async Task<PostgresException> FalhaAsync(string sql, params (string, object?)[] p) =>
        await Assert.ThrowsAsync<PostgresException>(() => Executar(sql, p));

    [FatoBanco]
    public async Task Sequencias_da_marina_comecam_em_0()
    {
        foreach (var s in new[] { "seq_celulares", "seq_marina_propostas", "seq_marina_historico", "seq_laudo_impressoes", "seq_marina_apelidos", "seq_marina_frase_usos" })
            Assert.Equal(0L, await Longo("SELECT start_value FROM pg_sequences WHERE schemaname = 'econ' AND sequencename = @s", ("s", s)));
    }

    [FatoBanco]
    public async Task Mover_linha_usa_id_estavel_e_sugestao_decidida_nao_muda_mais()
    {
        var (laudo, est, linhas) = await NovoLaudoAsync();
        var id = await Longo("""
            INSERT INTO econ.marina_propostas (laudo_id, origem, tipo, estrutura_id, linha_id, ref_linha_id, destino, forma)
            VALUES (@l, 'celular', 'mover', @e, @a, @r, 'apos', 'voz') RETURNING id
            """, ("l", laudo), ("e", est), ("a", linhas[0]), ("r", linhas[2]));
        Assert.StartsWith("MZ-", (string)(await Executar("SELECT codigo FROM econ.marina_propostas WHERE id = @i", ("i", id)))!);

        // sem destino, ou trocar a linha com ela mesma: recusado
        Assert.Equal("23514", (await FalhaAsync("INSERT INTO econ.marina_propostas (laudo_id, origem, tipo, linha_id) VALUES (@l, 'pc', 'mover', @a)", ("l", laudo), ("a", linhas[0]))).SqlState);
        Assert.Equal("23514", (await FalhaAsync("INSERT INTO econ.marina_propostas (laudo_id, origem, tipo, linha_id, ref_linha_id) VALUES (@l, 'pc', 'trocar_pos', @a, @a)", ("l", laudo), ("a", linhas[1]))).SqlState);

        await Executar("UPDATE econ.marina_propostas SET situacao = 'confirmada' WHERE id = @i", ("i", id));
        Assert.NotNull(await Executar("SELECT decidido_em FROM econ.marina_propostas WHERE id = @i", ("i", id)));
        Assert.Equal("23514", (await FalhaAsync("UPDATE econ.marina_propostas SET situacao = 'rejeitada' WHERE id = @i", ("i", id))).SqlState);
    }

    [FatoBanco]
    public async Task Historico_da_marina_nao_muda_nem_some()
    {
        var (laudo, _, _) = await NovoLaudoAsync();
        var h = await Longo("INSERT INTO econ.marina_historico (laudo_id, acao, onde, forma, texto) VALUES (@l, 'fila_impressao', 'celular', 'clique', 'Na fila do PC') RETURNING id", ("l", laudo));
        await FalhaAsync("UPDATE econ.marina_historico SET texto = 'outro' WHERE id = @h", ("h", h));
        await FalhaAsync("DELETE FROM econ.marina_historico WHERE id = @h", ("h", h));
        Assert.Equal("Na fila do PC", await Executar("SELECT texto FROM econ.marina_historico WHERE id = @h", ("h", h)));
    }

    [FatoBanco]
    public async Task Nada_se_apaga_nas_tabelas_novas()
    {
        foreach (var t in new[] { "celulares", "marina_propostas", "marina_historico", "marina_apelidos", "marina_frase_usos", "laudo_impressoes" })
            await FalhaAsync($"DELETE FROM econ.{t} WHERE false");
    }

    [FatoBanco]
    public async Task Fila_de_impressao_do_pc_so_com_laudo_confirmado()
    {
        var (laudo, _, _) = await NovoLaudoAsync();
        Assert.Equal("23514", (await FalhaAsync("INSERT INTO econ.laudo_impressoes (laudo_id, estado, pedido_em) VALUES (@l, 'na_fila', 'celular')", ("l", laudo))).SqlState);

        await Executar("UPDATE econ.laudos SET status = 'pronto' WHERE id = @l", ("l", laudo));
        var imp = await Longo("INSERT INTO econ.laudo_impressoes (laudo_id, estado, pedido_em) VALUES (@l, 'na_fila', 'celular') RETURNING id", ("l", laudo));
        Assert.Equal(1L, await Longo("SELECT count(*) FROM econ.vw_fila_impressao WHERE laudo_id = @l", ("l", laudo)));
        Assert.Equal("23505", (await FalhaAsync("INSERT INTO econ.laudo_impressoes (laudo_id, estado) VALUES (@l, 'na_fila')", ("l", laudo))).SqlState);   // uma vez só na fila

        // sair da fila para a impressora exige o nome dela; depois some da fila
        Assert.Equal("23514", (await FalhaAsync("UPDATE econ.laudo_impressoes SET estado = 'enviado' WHERE id = @i", ("i", imp))).SqlState);
        await Executar("UPDATE econ.laudo_impressoes SET estado = 'enviado', impressora = 'Impressora da recepção' WHERE id = @i", ("i", imp));
        Assert.Equal(0L, await Longo("SELECT count(*) FROM econ.vw_fila_impressao WHERE laudo_id = @l", ("l", laudo)));

        // PDF e celular ficam registrados, mas não entram na fila do PC
        await Executar("INSERT INTO econ.laudo_impressoes (laudo_id, saida, pedido_em, estado) VALUES (@l, 'pdf', 'celular', 'concluido')", ("l", laudo));
        await FalhaAsync("INSERT INTO econ.laudo_impressoes (laudo_id, saida, estado) VALUES (@l, 'celular', 'na_fila')", ("l", laudo));
    }

    [FatoBanco]
    public async Task Laudo_assinado_nao_recebe_sugestao()
    {
        var (laudo, est, _) = await NovoLaudoAsync();
        await Executar("UPDATE econ.laudos SET status = 'pronto' WHERE id = @l", ("l", laudo));
        await Executar("UPDATE econ.laudos SET status = 'assinado' WHERE id = @l", ("l", laudo));
        Assert.Equal("23514", (await FalhaAsync("INSERT INTO econ.marina_propostas (laudo_id, origem, tipo, estrutura_id, destino) VALUES (@l, 'pc', 'mover_estrutura', @e, 'inicio')",
            ("l", laudo), ("e", est))).SqlState);
    }
}
