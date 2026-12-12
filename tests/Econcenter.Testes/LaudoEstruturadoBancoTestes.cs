using Econcenter.Core.Dominio;
using Econcenter.Core.Laudo;
using Econcenter.Dados;
using Econcenter.Dados.Repositorios;
using Npgsql;

namespace Econcenter.Testes;

/// <summary>Mudanças aprovadas em 26/11/2026 (V004/V005) conferidas no PostgreSQL, como econcenter_app.</summary>
[Collection("banco")]
public class LaudoEstruturadoBancoTestes
{
    private static BancoEconcenter B => BancoTeste.Banco;
    private static string Unico(string p) => $"{p} {Guid.NewGuid():N}"[..(p.Length + 9)];

    private static async Task<T?> Escalar<T>(string sql, params (string, object?)[] p)
    {
        await using var con = await B.AbrirAsync();
        await using var c = new NpgsqlCommand(sql, con);
        foreach (var (n, v) in p) c.Parameters.AddWithValue(n, v ?? DBNull.Value);
        var r = await c.ExecuteScalarAsync();
        return r is null or DBNull ? default : (T)Convert.ChangeType(r, Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T));
    }

    // ---------------------------------------------------------------- A1 / A2 / A3

    [FatoBanco]
    public async Task V005_trouxe_os_modelos_da_medica()
    {
        Assert.True(await Escalar<long>("SELECT count(*) FROM econ.estrutura_frases") >= 531);
        Assert.True(await Escalar<long>("SELECT count(*) FROM econ.conclusoes_modelo") >= 211);
        Assert.Equal(33, await Escalar<long>("SELECT count(*) FROM econ.modelo_linhas WHERE revisar"));
        var mamas = await Escalar<long>("SELECT id FROM econ.exames WHERE nome = 'Mamas e regiões axilares' AND ativo");
        var modelos = await LaudoModelosRepositorio.ModelosDoExameAsync(B, mamas);
        Assert.True(modelos.Count >= 10);
        Assert.True(modelos[0].Padrao);   // padrão primeiro no seletor
        Assert.Equal(1, modelos.Count(m => m.Padrao));
    }

    [FatoBanco]
    public async Task Nota_fiscal_e_imagens_fora_do_sistema()
    {
        var catalogo = await PerfisRepositorio.CatalogoAsync(B);
        Assert.Equal(27, catalogo.Count);   // 24 + cfg_pagto (V007) + wa_atender (V010) + marina_usar (V013)
        Assert.DoesNotContain(catalogo, p => p.Chave == "fin_nf");
        Assert.Equal("Ver relatório (receita e atendimentos)", catalogo.Single(p => p.Chave == "fin_ver").Descricao);
        Assert.Equal("Assinatura digital", catalogo.Single(p => p.Chave == "cfg_ass").Descricao);
        var cfg = await ConfiguracoesRepositorio.ObterAsync(B);
        Assert.Equal("false", cfg["imagens.habilitadas"]);
        Assert.Equal("false", cfg["nfse.habilitada"]);
    }

    [FatoBanco]
    public async Task Estimativa_do_abdome_total_padrao_da_medica_e_uma_pagina()
    {
        var exame = await Escalar<long>("SELECT id FROM econ.exames WHERE nome = 'Abdome total' AND ativo");
        var padrao = (await LaudoModelosRepositorio.ModelosDoExameAsync(B, exame))[0];
        var modelo = (await LaudoModelosRepositorio.ModeloAsync(B, padrao.Id))!;
        Assert.True(modelo.Estruturas.Count > 3);
        var e = EstimadorPagina.Estimar(modelo.ParaMontar());
        Assert.Equal(1, e.Paginas);
        Assert.InRange(e.Percentual, 30, 100);
    }

    // ---------------------------------------------------------------- A4 Exames → Laudo

    private static async Task<EstruturaCatalogo> EstruturaDoCatalogo(string nome) =>
        (await CatalogoRepositorio.ListarAsync(B, false)).First(e => e.Nome == nome);

    [FatoBanco]
    public async Task Modelo_criado_em_Exames_aparece_no_seletor_do_Laudo()
    {
        var figado = await EstruturaDoCatalogo("Fígado");
        var exame = ExameEdicao.Novo();
        exame.Nome = Unico("Exame modelos");
        exame.Preco = "150,00";
        exame.Modelos[0].Titulo = "ULTRASSONOGRAFIA TESTE";
        exame.Modelos[0].Estruturas.Add(new EstruturaModeloEdicao
        {
            EstruturaId = figado.Id, Nome = figado.Nome,
            Linhas =
            [
                new() { Texto = "Fígado mede {c1} cm.", Campos = [new() { Chave = "c1", Tipo = TipoCampo.Numero, Unidade = "cm" }] },
                new() { Texto = "Linha opcional.", ImpressaPadrao = false },
                new() { Texto = "   " },   // linha nova vazia é descartada
            ],
        });
        var id = await ExamesRepositorio.SalvarAsync(B, exame);

        var seletor = await LaudoModelosRepositorio.ModelosDoExameAsync(B, id);
        Assert.Equal([("Padrão", true)], seletor.Select(m => (m.Nome, m.Padrao)));
        var modelo = (await LaudoModelosRepositorio.ModeloAsync(B, seletor[0].Id))!;
        var linhas = modelo.Estruturas.Single().Linhas;
        Assert.Equal(2, linhas.Count);
        Assert.Equal("cm", linhas[0].Campos.Single().Unidade);

        // Linha opcional vem desmarcada no laudo
        var montado = MontadorLaudo.Montar(modelo.ParaMontar());
        Assert.Contains(montado.Blocos, b => b.Texto == "Fígado mede ____ cm.");
        Assert.DoesNotContain(montado.Blocos, b => b.Texto == "Linha opcional.");

        // Cópia do modelo vira o padrão; o antigo é desativado → o seletor muda na hora
        var ed = (await ExamesRepositorio.ObterAsync(B, id))!;
        var copia = ed.Modelos[0].Copiar("Com contraste");
        ed.Modelos.Add(copia);
        foreach (var m in ed.Modelos) m.Padrao = false;
        copia.Padrao = true;
        ed.Modelos[0].Ativo = false;
        await ExamesRepositorio.SalvarAsync(B, ed);
        seletor = await LaudoModelosRepositorio.ModelosDoExameAsync(B, id);
        Assert.Equal([("Com contraste", true)], seletor.Select(m => (m.Nome, m.Padrao)));
        Assert.Equal(2, (await LaudoModelosRepositorio.ModeloAsync(B, seletor[0].Id))!.Estruturas.Single().Linhas.Count);

        // Rascunho com o modelo desativado continua lendo o que tinha
        Assert.NotNull(await LaudoModelosRepositorio.ModeloAsync(B, modelo.Id));

        // Gravar de novo com a leitura velha → conflito, e a tela não fica com ids de linhas não gravadas
        var velho = ed.Modelos[1].Estruturas.Single().Linhas[0];
        ed.Modelos[1].Estruturas.Single().Linhas.Add(new LinhaModeloEdicao { Texto = "Nova." });
        var idsAntes = ed.Modelos[1].Estruturas.Single().Linhas.Select(l => l.Id).ToList();
        await Assert.ThrowsAsync<ConflitoEdicaoException>(() => ExamesRepositorio.SalvarAsync(B, ed));
        Assert.Equal(idsAntes, ed.Modelos[1].Estruturas.Single().Linhas.Select(l => l.Id));
        Assert.NotNull(velho.Id);
    }

    [FatoBanco]
    public async Task Exame_precisa_de_nome_preco_e_linha_concluida()
    {
        var e = ExameEdicao.Novo();
        e.Nome = Unico("Sem preço");
        await Assert.ThrowsAsync<RegraNegocioException>(() => ExamesRepositorio.SalvarAsync(B, e));
        e.Preco = "10";
        e.Modelos[0].Estruturas.Add(new EstruturaModeloEdicao { Nome = "X", Linhas = [new() { Texto = "a", Editando = true }] });
        var ex = await Assert.ThrowsAsync<RegraNegocioException>(() => ExamesRepositorio.SalvarAsync(B, e));
        Assert.Contains("linhas em edição", ex.Message);
    }

    [FatoBanco]
    public async Task Linha_guardada_nas_palavras_chave_entra_na_biblioteca()
    {
        var baco = await EstruturaDoCatalogo("Baço");
        var texto = Unico("Baço acessório");
        var exame = ExameEdicao.Novo();
        exame.Nome = Unico("Exame guardar");
        exame.Preco = "1";
        exame.Modelos[0].Estruturas.Add(new EstruturaModeloEdicao
        {
            EstruturaId = baco.Id, Nome = baco.Nome, Linhas = [new() { Texto = texto, GuardarNasPalavras = true }],
        });
        await ExamesRepositorio.SalvarAsync(B, exame);
        Assert.Contains(await LaudoModelosRepositorio.FrasesAsync(B, baco.Id, texto), f => f.Texto == texto);
    }

    [FatoBanco]
    public async Task Catalogo_vinculo_remover_restaurar_e_renomear()
    {
        var origem = await CatalogoRepositorio.CriarAsync(B, Unico("Origem"));
        var destinoNome = Unico("Destino");
        var destino = await CatalogoRepositorio.CriarAsync(B, destinoNome);
        await Assert.ThrowsAsync<RegraNegocioException>(() => CatalogoRepositorio.CriarAsync(B, destinoNome.ToUpperInvariant()));

        var frase = await CatalogoRepositorio.SalvarFraseAsync(B, origem, new FraseEdicao
        {
            Rotulo = "CISTO", Texto = "Cisto de {c1} cm.", Campos = [new() { Chave = "c1", Tipo = TipoCampo.Numero, Unidade = "cm" }],
            ConclusaoSugerida = "Cisto simples.",
        });

        // Vincular: aparece no destino (vw_frases_da_estrutura), sem copiar
        await CatalogoRepositorio.VincularAsync(B, destino, frase);
        await Assert.ThrowsAsync<RegraNegocioException>(() => CatalogoRepositorio.VincularAsync(B, destino, frase));
        var noDestino = (await CatalogoRepositorio.FrasesAsync(B, destino, false)).Single();
        Assert.True(noDestino.Vinculada);
        Assert.StartsWith("Origem", noDestino.Origem);
        Assert.Single(await LaudoModelosRepositorio.FrasesAsync(B, destino, null));
        Assert.Contains(destinoNome, (await CatalogoRepositorio.FrasesAsync(B, origem, false)).Single().TambemEm);

        // Editar na origem muda nas duas
        var f = (await CatalogoRepositorio.FrasesAsync(B, origem, false)).Single();
        await CatalogoRepositorio.SalvarFraseAsync(B, origem, new FraseEdicao { Id = f.Id, VersaoLinha = f.VersaoLinha, Texto = "Cisto editado." });
        Assert.Equal("Cisto editado.", (await LaudoModelosRepositorio.FrasesAsync(B, destino, null)).Single().Texto);

        // Desvincular = ativo false no vínculo
        await CatalogoRepositorio.AlternarVinculoAsync(B, noDestino.VinculoId!.Value, noDestino.VinculoVersao, false);
        Assert.Empty(await LaudoModelosRepositorio.FrasesAsync(B, destino, null));

        // Remover a frase tira do laudo; restaurar devolve
        f = (await CatalogoRepositorio.FrasesAsync(B, origem, false)).Single();
        var v = await CatalogoRepositorio.AlternarFraseAsync(B, f.Id, f.VersaoLinha, false);
        Assert.Empty(await LaudoModelosRepositorio.FrasesAsync(B, origem, null));
        Assert.Single(await CatalogoRepositorio.FrasesAsync(B, origem, incluirRemovidas: true));
        await CatalogoRepositorio.AlternarFraseAsync(B, f.Id, v, true);
        Assert.Single(await LaudoModelosRepositorio.FrasesAsync(B, origem, null));

        // Renomear muda nos exames que usam
        var exame = ExameEdicao.Novo();
        exame.Nome = Unico("Exame catálogo");
        exame.Preco = "1";
        exame.Modelos[0].Estruturas.Add(new EstruturaModeloEdicao { EstruturaId = origem, Nome = "Origem", Linhas = [new() { Texto = "x." }] });
        var exameId = await ExamesRepositorio.SalvarAsync(B, exame);
        var est = (await CatalogoRepositorio.ListarAsync(B, false)).Single(e => e.Id == origem);
        Assert.Equal(1, est.Exames);
        var novoNome = Unico("Renomeada");
        await CatalogoRepositorio.RenomearAsync(B, origem, est.VersaoLinha, novoNome);
        Assert.Equal(novoNome, (await ExamesRepositorio.ObterAsync(B, exameId))!.Modelos[0].Estruturas.Single().Nome);
        Assert.Contains(exame.Nome, await CatalogoRepositorio.UsoAsync(B, origem));
    }

    [FatoBanco]
    public async Task Conclusoes_normaliza_nao_duplica_e_filtra_por_exame()
    {
        var abdome = await Escalar<long>("SELECT id FROM econ.exames WHERE nome = 'Abdome total' AND ativo");
        var tireoide = await Escalar<long>("SELECT id FROM econ.exames WHERE nome = 'Tireoide' AND ativo");
        var marca = Guid.NewGuid().ToString("N")[..8];
        var id = await ConclusoesRepositorio.SalvarAsync(B, null, 0, $"  esteatose   hepática {marca} grau {{c1}} ", [new() { Chave = "c1", Tipo = TipoCampo.Escolha, Opcoes = ["leve", "moderado"], Padrao = "leve" }], abdome);

        var c = (await ConclusoesRepositorio.ListarAsync(B, marca, false, null, false)).Single();
        Assert.Equal($"Esteatose hepática {marca} grau {{c1}}.", c.Texto);
        Assert.Equal("Abdome total", c.ExameNome);
        Assert.Equal(c.Id, (await ConclusoesRepositorio.ListarAsync(B, null, false, null, false))[0].Id);   // nova entra no topo

        await Assert.ThrowsAsync<RegraNegocioException>(() => ConclusoesRepositorio.SalvarAsync(B, null, 0, $"Esteatose hepatica {marca} grau {{c1}}.", [], null));
        await Assert.ThrowsAsync<RegraNegocioException>(() => ConclusoesRepositorio.SalvarAsync(B, null, 0, new string('a', 601), [], null));

        // No laudo: gerais + as do exame
        Assert.Contains(await LaudoModelosRepositorio.ConclusoesAsync(B, abdome, marca), x => x.Id == id);
        Assert.DoesNotContain(await LaudoModelosRepositorio.ConclusoesAsync(B, tireoide, marca), x => x.Id == id);
        Assert.NotEmpty(await LaudoModelosRepositorio.ConclusoesAsync(B, tireoide, null));

        // Mover ↓ e remover/restaurar
        await ConclusoesRepositorio.MoverAsync(B, id, 1);
        Assert.NotEqual(id, (await ConclusoesRepositorio.ListarAsync(B, null, false, null, true))[0].Id);
        c = (await ConclusoesRepositorio.ListarAsync(B, marca, false, null, false)).Single();   // mover muda a versão da linha
        var v = await ConclusoesRepositorio.AlternarAsync(B, id, c.VersaoLinha, false);
        Assert.DoesNotContain(await LaudoModelosRepositorio.ConclusoesAsync(B, abdome, marca), x => x.Id == id);
        await ConclusoesRepositorio.AlternarAsync(B, id, v, true);

        // Editar com versão velha → conflito
        await Assert.ThrowsAsync<ConflitoEdicaoException>(() => ConclusoesRepositorio.SalvarAsync(B, id, c.VersaoLinha, "Outro texto " + marca, [], null));
        await Assert.ThrowsAsync<ConflitoEdicaoException>(() => ConclusoesRepositorio.AlternarAsync(B, id, c.VersaoLinha, false));
    }

    // ---------------------------------------------------------------- laudo_versoes imutável

    internal static async Task<(long Paciente, long Atendimento, long AtendimentoExame)> CriarAtendimento(
        DateTime quando, string status, string exameNome, decimal valor)
    {
        await using var con = await B.AbrirAsync();
        await using var c = new NpgsqlCommand("""
            WITH p AS (INSERT INTO econ.pacientes (nome) VALUES (@n) RETURNING id),
                 a AS (INSERT INTO econ.atendimentos (paciente_id, data_hora, status) SELECT id, @q, @s FROM p RETURNING id, paciente_id),
                 ae AS (INSERT INTO econ.atendimento_exames (atendimento_id, numero, exame_id, valor)
                        SELECT a.id, 1, (SELECT id FROM econ.exames WHERE nome = @e AND ativo ORDER BY id LIMIT 1), @v FROM a RETURNING id)
            SELECT a.paciente_id, a.id, ae.id FROM a, ae
            """, con);
        c.Parameters.AddWithValue("n", Unico("Paciente"));
        c.Parameters.AddWithValue("q", quando.ToUniversalTime());
        c.Parameters.AddWithValue("s", status);
        c.Parameters.AddWithValue("e", exameNome);
        c.Parameters.AddWithValue("v", valor);
        await using var r = await c.ExecuteReaderAsync();
        await r.ReadAsync();
        return (r.GetInt64(0), r.GetInt64(1), r.GetInt64(2));
    }

    [FatoBanco]
    public async Task Versao_do_laudo_e_imutavel_e_aparece_nos_anteriores()
    {
        var (pac, _, ae) = await CriarAtendimento(DateTime.Now, "finalizado", "Abdome total", 180m);
        var laudo = await Escalar<long>("INSERT INTO econ.laudos (atendimento_exame_id) VALUES (@ae) RETURNING id", ("ae", ae));
        var versao = await Escalar<int>(
            "INSERT INTO econ.laudo_versoes (laudo_id, versao, motivo, texto_final) VALUES (@l, 0, 'pronto', 'TEXTO') RETURNING versao", ("l", laudo));
        Assert.Equal(1, versao);   // o banco numera

        await using var con = await B.AbrirAsync();
        await using var up = new NpgsqlCommand("UPDATE econ.laudo_versoes SET texto_final = 'x' WHERE laudo_id = @l", con);
        up.Parameters.AddWithValue("l", laudo);
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, (await Assert.ThrowsAsync<PostgresException>(() => up.ExecuteNonQueryAsync())).SqlState);

        Assert.Equal("TEXTO", await Escalar<string>("SELECT texto_final FROM econ.vw_laudos_anteriores WHERE paciente_id = @p", ("p", pac)));
    }

    // ---------------------------------------------------------------- A6 Financeiro e despesas

    [FatoBanco]
    public async Task Receita_por_periodo_sem_cancelados()
    {
        // Um dia só deste teste, bem longe no futuro (o banco de teste guarda tudo)
        var dia = new DateOnly(2100, 1, 1).AddDays(Random.Shared.Next(0, 300_000));
        var dt = dia.ToDateTime(new TimeOnly(14, 0));
        await CriarAtendimento(dt, "finalizado", "Abdome total", 180m);
        await CriarAtendimento(dt.AddMinutes(20), "finalizado", "Tireoide", 200m);
        await CriarAtendimento(dt.AddMinutes(30), "laudo", "Tireoide", 200m);   // V007: só Finalizou conta
        await CriarAtendimento(dt.AddMinutes(40), "cancelado", "Tireoide", 200m);
        await CriarAtendimento(dt.AddMinutes(60), "faltou", "Tireoide", 200m);

        var r = await FinanceiroRepositorio.ResumoAsync(B, dia, dia);
        Assert.Equal(new ResumoReceita(2, 2, 380m), r);
        var porExame = await FinanceiroRepositorio.PorExameAsync(B, dia, dia);
        Assert.Equal([("Tireoide", 1L, 200m), ("Abdome total", 1L, 180m)], porExame.Select(x => (x.Exame, x.Quantidade, x.Receita)));
        Assert.Equal(380m, (await FinanceiroRepositorio.PorDiaAsync(B, dia, dia)).Single().Receita);
        Assert.Equal(2, (await FinanceiroRepositorio.ItensDoDiaAsync(B, dia)).Count);
        Assert.Equal(0m, (await FinanceiroRepositorio.ResumoAsync(B, dia.AddDays(1), dia.AddDays(1))).Receita);
        await Assert.ThrowsAsync<RegraNegocioException>(() => FinanceiroRepositorio.ResumoAsync(B, dia, dia.AddDays(-1)));
    }

    [Fact]
    public void Periodo_padrao_e_o_mes_atual() =>
        Assert.Equal((new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28)), FinanceiroRepositorio.MesAtual(new DateOnly(2026, 2, 17)));

    [FatoBanco]
    public async Task Despesa_pago_em_aberto_editar_excluir_e_restaurar()
    {
        var comp = new DateOnly(2100, 1, 1).AddDays(Random.Shared.Next(0, 300_000));
        var d = new DespesaEdicao { Descricao = "Energia teste", Valor = "350,00", Competencia = comp };
        var id = await DespesasRepositorio.SalvarAsync(B, d);
        var lida = (await DespesasRepositorio.ListarAsync(B, comp, comp, null, false)).Single(x => x.Id == id);
        Assert.Equal((DespesasRepositorio.EmAberto, (DateOnly?)null), (lida.Situacao, lida.PagoEm));

        // Marcar pago sem data → o trigger preenche com hoje
        await DespesasRepositorio.SalvarAsync(B, new DespesaEdicao
        {
            Id = id, VersaoLinha = lida.VersaoLinha, Descricao = lida.Descricao, Valor = "350", Competencia = comp, Paga = true,
        });
        lida = (await DespesasRepositorio.ListarAsync(B, comp, comp, DespesasRepositorio.Pago, false)).Single(x => x.Id == id);
        Assert.True(lida.Paga);
        Assert.NotNull(lida.PagoEm);

        // Voltar para em aberto limpa a data
        await DespesasRepositorio.SalvarAsync(B, new DespesaEdicao
        {
            Id = id, VersaoLinha = lida.VersaoLinha, Descricao = "Energia corrigida", Valor = "360", Competencia = comp, Paga = false, PagoEm = comp,
        });
        var aberta = (await DespesasRepositorio.ListarAsync(B, comp, comp, DespesasRepositorio.EmAberto, false)).Single(x => x.Id == id);
        Assert.Null(aberta.PagoEm);
        Assert.Equal(360m, aberta.Valor);

        // Edição com versão velha → conflito
        await Assert.ThrowsAsync<ConflitoEdicaoException>(() => DespesasRepositorio.SalvarAsync(B, new DespesaEdicao
        {
            Id = id, VersaoLinha = lida.VersaoLinha, Descricao = "x", Valor = "1", Competencia = comp,
        }));

        // Excluir = desativar; restaurar
        var v = await DespesasRepositorio.AlternarAsync(B, id, aberta.VersaoLinha, false);
        Assert.DoesNotContain(await DespesasRepositorio.ListarAsync(B, comp, comp, null, false), x => x.Id == id);
        Assert.Contains(await DespesasRepositorio.ListarAsync(B, comp, comp, null, true), x => x.Id == id && !x.Ativo);
        await DespesasRepositorio.AlternarAsync(B, id, v, true);
        Assert.NotEmpty(await DespesasRepositorio.CategoriasAsync(B));
    }
}
