using Econcenter.Core.Dominio;
using Econcenter.Dados;
using Econcenter.Dados.Marina;
using Econcenter.Dados.Repositorios;

namespace Econcenter.Testes;

/// <summary>
/// MarinaRepositorio no banco de teste: sugestão pendente, decisão (com foto de antes), conflito, desfazer um passo por vez
/// e mudança de lugar pelo id. Casos portados de docs/marina/testes/especificacao.js (decisão, conflito, desfazer, restaurar).
/// </summary>
[Collection("banco")]
public class MarinaRepositorioTestes
{
    private static BancoEconcenter B => BancoTeste.Banco;
    private static readonly QuemPediu Voz = new("pc", "voz");

    private static async Task<LaudoEdicao> Ler(long laudo) => (await LaudoRepositorio.LerAsync(B, laudo))!;
    private static string[] Textos(LaudoEdicao l, string est) => [.. l.Estruturas.Single(e => e.Nome == est).Linhas.Select(x => x.Texto)];
    private static async Task<Dictionary<long, int>> Vistas(long laudo) =>
        (await MarinaRepositorio.PendentesAsync(B, laudo)).ToDictionary(p => p.Id, p => p.VersaoLinha);

    [FatoBanco]
    public async Task Estrutura_nova_aceita_linha_pelo_botao()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        var l = await Ler(t.Laudo);
        await MarinaRepositorio.AplicarDiretoAsync(B, AcoesDaDoutora.IncluirEstrutura(l, "Rim", l.Estruturas[0]), QuemPediu.PcClique);
        l = await Ler(t.Laudo);
        var rim = l.Estruturas.Single(e => e.Nome == "Rim");
        await MarinaRepositorio.AplicarDiretoAsync(B, AcoesDaDoutora.IncluirNoFim(l, rim, AcoesDaDoutora.Digitado("Rim de aspecto habitual.")), QuemPediu.PcClique);
        Assert.Equal(["Rim de aspecto habitual."], Textos(await Ler(t.Laudo), "Rim"));
    }

    [Fact]
    public void Titulo_fixo_usa_o_do_modelo_ou_o_nome_do_exame()
    {
        Assert.Equal("ULTRASSONOGRAFIA DO ABDOME", new LaudoEdicao { Titulo = " ULTRASSONOGRAFIA DO ABDOME ", Exame = "Abdome" }.TituloFixo);
        Assert.Equal("ULTRASSONOGRAFIA · PÉLVICA", new LaudoEdicao { Titulo = "ULTRASSONOGRAFIA ", Exame = "Pélvica" }.TituloFixo);
    }

    [FatoBanco]
    public async Task Sugestao_fica_pendente_e_nao_muda_o_laudo()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        await MarinaRepositorio.ProporAsync(B, new PropostaMarina { LaudoId = t.Laudo, Tipo = TipoProposta.Tirar, Estrutura = "Fígado", LinhaId = t.LinhasFigado[1] }, Voz);
        var pend = await MarinaRepositorio.PendentesAsync(B, t.Laudo);
        Assert.Single(pend);
        Assert.StartsWith("MZ-", pend[0].Codigo);
        Assert.Equal(3, Textos(await Ler(t.Laudo), "Fígado").Length);
        Assert.Equal("propor", (await MarinaRepositorio.HistoricoAsync(B, t.Laudo)).Single().Acao);
    }

    [FatoBanco]
    public async Task Confirmar_aplica_e_desfazer_volta_o_laudo_e_o_amarelo()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        await MarinaRepositorio.ProporAsync(B, new PropostaMarina
        {
            LaudoId = t.Laudo, Tipo = TipoProposta.Trocar, Estrutura = "Fígado", LinhaId = t.LinhasFigado[1], Nova = new LinhaNova("Esteatose {c1}.", null,
                new Dictionary<string, string?> { ["c1"] = "leve" }),
        }, Voz);
        Assert.Equal(1, await MarinaRepositorio.DecidirAsync(B, t.Laudo, await Vistas(t.Laudo), confirmar: true, Voz));

        var l = await Ler(t.Laudo);
        var linha = l.Estruturas[0].Linhas[1];
        Assert.Equal(t.LinhasFigado[1], linha.Id);            // mesmo id
        Assert.Equal("Esteatose {c1}.", linha.Texto);
        Assert.Equal("Esteatose leve.", await LaudoDeTeste.ExecutarAsync(B, "SELECT texto_final FROM econ.laudo_linhas WHERE id = @i", ("i", linha.Id)));
        Assert.Empty(await MarinaRepositorio.PendentesAsync(B, t.Laudo));

        Assert.NotNull(await MarinaRepositorio.DesfazerAsync(B, t.Laudo, Voz));
        Assert.Equal("Ecotextura homogênea.", Textos(await Ler(t.Laudo), "Fígado")[1]);
        Assert.Single(await MarinaRepositorio.PendentesAsync(B, t.Laudo));     // a sugestão voltou ao amarelo
    }

    [FatoBanco]
    public async Task Rejeitar_e_desfazer_volta_a_sugestao()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        await MarinaRepositorio.ProporAsync(B, new PropostaMarina { LaudoId = t.Laudo, Tipo = TipoProposta.Tirar, Estrutura = "Baço", LinhaId = t.LinhasBaco[0] }, Voz);
        await MarinaRepositorio.DecidirAsync(B, t.Laudo, await Vistas(t.Laudo), confirmar: false, Voz);
        Assert.Empty(await MarinaRepositorio.PendentesAsync(B, t.Laudo));
        Assert.Equal(2, Textos(await Ler(t.Laudo), "Baço").Length);
        await MarinaRepositorio.DesfazerAsync(B, t.Laudo, Voz);
        Assert.Single(await MarinaRepositorio.PendentesAsync(B, t.Laudo));
    }

    [FatoBanco]
    public async Task Botao_da_doutora_entra_direto_e_desfazer_volta_so_o_laudo()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        await MarinaRepositorio.AplicarDiretoAsync(B, new PropostaMarina { LaudoId = t.Laudo, Tipo = TipoProposta.Tirar, Estrutura = "Fígado", LinhaId = t.LinhasFigado[0] },
            QuemPediu.PcClique);
        Assert.Equal(2, Textos(await Ler(t.Laudo), "Fígado").Length);
        Assert.Empty(await MarinaRepositorio.PendentesAsync(B, t.Laudo));
        Assert.Equal("Voltei o laudo a como estava.", await MarinaRepositorio.DesfazerAsync(B, t.Laudo, QuemPediu.PcClique));
        Assert.Equal(3, Textos(await Ler(t.Laudo), "Fígado").Length);
        Assert.Empty(await MarinaRepositorio.PendentesAsync(B, t.Laudo));      // sem amarelo
    }

    [FatoBanco]
    public async Task Versao_velha_da_conflito_e_nada_e_gravado()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        var id = await MarinaRepositorio.ProporAsync(B, new PropostaMarina
        {
            LaudoId = t.Laudo, Tipo = TipoProposta.Incluir, Estrutura = "Fígado", EstruturaId = t.Figado, Nova = new LinhaNova("Vesícula ok."),
        }, Voz);
        var vista = (await MarinaRepositorio.LerAsync(B, id))!.VersaoLinha;
        await MarinaRepositorio.EditarAsync(B, id, vista, new LinhaNova("Vesícula sem cálculos."), new QuemPediu("celular", "voz"));   // outro aparelho editou
        await Assert.ThrowsAsync<ConflitoEdicaoException>(() =>
            MarinaRepositorio.DecidirAsync(B, t.Laudo, new Dictionary<long, int> { [id] = vista }, confirmar: true, Voz));
        Assert.Equal(3, Textos(await Ler(t.Laudo), "Fígado").Length);
        var p = (await MarinaRepositorio.LerAsync(B, id))!;
        Assert.True(p.Editada);
        Assert.Equal(SituacaoProposta.Pendente, p.Situacao);
        await MarinaRepositorio.DecidirAsync(B, t.Laudo, new Dictionary<long, int> { [id] = p.VersaoLinha }, confirmar: true, Voz);
        Assert.Equal("Vesícula sem cálculos.", Textos(await Ler(t.Laudo), "Fígado")[3]);
    }

    [FatoBanco]
    public async Task Mover_pelo_id_grava_a_ordem_e_desfazer_volta()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        await MarinaRepositorio.AplicarDiretoAsync(B, new PropostaMarina
        {
            LaudoId = t.Laudo, Tipo = TipoProposta.Mover, Estrutura = "Fígado", EstruturaId = t.Figado, LinhaId = t.LinhasFigado[0],
            Destino = "apos", RefLinhaId = t.LinhasFigado[2],
        }, QuemPediu.PcClique);
        var l = await Ler(t.Laudo);
        Assert.Equal(new long?[] { t.LinhasFigado[1], t.LinhasFigado[2], t.LinhasFigado[0] }, l.Estruturas[0].Linhas.Select(x => x.Id));
        Assert.Equal(3, PosicoesLaudo.NumeroDaLinha(l, t.LinhasFigado[0]));
        await MarinaRepositorio.DesfazerAsync(B, t.Laudo, QuemPediu.PcClique);
        Assert.Equal(new long?[] { t.LinhasFigado[0], t.LinhasFigado[1], t.LinhasFigado[2] }, (await Ler(t.Laudo)).Estruturas[0].Linhas.Select(x => x.Id));
    }

    [FatoBanco]
    public async Task Estrutura_muda_de_lugar_com_as_linhas()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        await MarinaRepositorio.AplicarDiretoAsync(B, new PropostaMarina
        {
            LaudoId = t.Laudo, Tipo = TipoProposta.MoverEstrutura, Estrutura = "Baço", EstruturaId = t.Baco, Destino = "inicio",
        }, QuemPediu.PcClique);
        var l = await Ler(t.Laudo);
        Assert.Equal(["Baço", "Fígado"], l.Estruturas.Select(e => e.Nome));
        Assert.Equal(2, l.Estruturas[0].Linhas.Count);
    }

    [FatoBanco]
    public async Task Estrutura_nova_e_desfazer_tira_ela_sem_apagar()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        await MarinaRepositorio.ProporAsync(B, new PropostaMarina
        {
            LaudoId = t.Laudo, Tipo = TipoProposta.IncluirEstrutura, Estrutura = "Rins", RefEstruturaId = t.Figado, Nova = new LinhaNova("Rins normais."),
        }, Voz);
        await MarinaRepositorio.DecidirAsync(B, t.Laudo, await Vistas(t.Laudo), confirmar: true, Voz);
        Assert.Equal(["Fígado", "Rins", "Baço"], (await Ler(t.Laudo)).Estruturas.Select(e => e.Nome));
        await MarinaRepositorio.DesfazerAsync(B, t.Laudo, Voz);
        Assert.Equal(["Fígado", "Baço"], (await Ler(t.Laudo)).Estruturas.Select(e => e.Nome));
        Assert.Equal(1L, await LaudoDeTeste.LongoAsync(B, "SELECT count(*) FROM econ.laudo_estruturas WHERE laudo_id = @l AND nome = 'Rins' AND removida", ("l", t.Laudo)));
    }

    [FatoBanco]
    public async Task Desfazer_volta_um_passo_por_vez()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        await MarinaRepositorio.AplicarDiretoAsync(B, new PropostaMarina { LaudoId = t.Laudo, Tipo = TipoProposta.Tirar, Estrutura = "Fígado", LinhaId = t.LinhasFigado[2] }, QuemPediu.PcClique);
        await MarinaRepositorio.AplicarDiretoAsync(B, new PropostaMarina
        {
            LaudoId = t.Laudo, Tipo = TipoProposta.Conclusao, Modo = "trocar", Nova = new LinhaNova("Esteatose hepática."),
        }, QuemPediu.PcClique);
        Assert.Equal("Esteatose hepática.", (await Ler(t.Laudo)).Conclusao);

        await MarinaRepositorio.DesfazerAsync(B, t.Laudo, QuemPediu.PcClique);     // volta a conclusão
        var l = await Ler(t.Laudo);
        Assert.Equal("Exame normal.", l.Conclusao);
        Assert.Equal(2, Textos(l, "Fígado").Length);
        await MarinaRepositorio.DesfazerAsync(B, t.Laudo, QuemPediu.PcClique);     // volta a linha
        Assert.Equal(3, Textos(await Ler(t.Laudo), "Fígado").Length);
        Assert.Null(await MarinaRepositorio.DesfazerAsync(B, t.Laudo, QuemPediu.PcClique));
    }

    [FatoBanco]
    public async Task Mudanca_tira_a_marca_de_revisada()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        await MarinaRepositorio.RevisarAsync(B, t.Laudo, t.Figado, revisada: true, QuemPediu.PcClique);
        Assert.True(await MarinaRepositorio.RevisadaAsync(B, t.Figado));
        await MarinaRepositorio.AplicarDiretoAsync(B, new PropostaMarina { LaudoId = t.Laudo, Tipo = TipoProposta.Tirar, Estrutura = "Fígado", LinhaId = t.LinhasFigado[0] }, QuemPediu.PcClique);
        Assert.False(await MarinaRepositorio.RevisadaAsync(B, t.Figado));
        Assert.Contains(await MarinaRepositorio.HistoricoAsync(B, t.Laudo), h => h.Acao == "revisar");
    }

    [FatoBanco]
    public async Task Confirmar_exame_so_sem_amarelo_e_laudo_pronto_nao_muda()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        await MarinaRepositorio.ProporAsync(B, new PropostaMarina { LaudoId = t.Laudo, Tipo = TipoProposta.Tirar, Estrutura = "Baço", LinhaId = t.LinhasBaco[1] }, Voz);
        var aberto = await Ler(t.Laudo);
        await Assert.ThrowsAsync<RegraNegocioException>(() => MarinaRepositorio.FinalizarAsync(B, aberto, Voz));
        await MarinaRepositorio.DecidirAsync(B, t.Laudo, await Vistas(t.Laudo), confirmar: false, Voz);
        await MarinaRepositorio.FinalizarAsync(B, await Ler(t.Laudo), Voz);
        Assert.Equal(StatusLaudo.Pronto, (await Ler(t.Laudo)).Status);

        // Laudo pronto não recebe sugestão nova (V014: só em elaboração)
        await Assert.ThrowsAsync<RegraNegocioException>(() =>
            MarinaRepositorio.ProporAsync(B, new PropostaMarina { LaudoId = t.Laudo, Tipo = TipoProposta.Tirar, Estrutura = "Baço", LinhaId = t.LinhasBaco[0] }, Voz));
        Assert.Contains(await MarinaRepositorio.HistoricoAsync(B, t.Laudo), h => h.Acao == "finalizar");
    }
}
