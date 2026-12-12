using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Econcenter.Dados;
using Econcenter.Dados.Marina;
using Econcenter.Dados.Repositorios;
using Econcenter.Core.Dominio;

namespace Econcenter.Testes;

/// <summary>
/// Parte 09 — vários computadores ao mesmo tempo: o que outro aparelho faz nas sugestões chega pelo NOTIFY
/// (a tela Laudos recarrega), o que o próprio computador faz não volta, e decidir uma sugestão que mudou em outro
/// computador não grava nada e diz "Esta sugestão foi alterada em outro computador".
/// </summary>
[Collection("banco")]
public class MarinaTempoRealTestes
{
    private static BancoEconcenter B => BancoTeste.Banco;

    private static BancoEconcenter Computador(string estacao)
    {
        var b = new BancoEconcenter(BancoTeste.StringConexao, estacao);
        b.DefinirUsuario(0);
        return b;
    }

    private static PropostaMarina Tirar(LaudoDeTeste.Criado t, int i) =>
        new() { LaudoId = t.Laudo, Tipo = TipoProposta.Tirar, Estrutura = "Fígado", LinhaId = t.LinhasFigado[i] };

    private static async Task Esperar(Func<bool> ok)
    {
        for (var i = 0; i < 50 && !ok(); i++) await Task.Delay(100);
    }

    [FatoBanco]
    public async Task Sugestao_de_outro_aparelho_chega_e_a_do_proprio_computador_nao()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        var sufixo = Guid.NewGuid().ToString("N")[..6];
        var pc = Computador("PC-LAUDO-" + sufixo);
        var celular = Computador("CELULAR-" + sufixo);
        var chegou = new ConcurrentQueue<EscutaMudancas.Mudanca>();
        await using var escuta = pc.CriarEscuta();
        escuta.AoMudar += chegou.Enqueue;
        escuta.Iniciar();
        await Task.Delay(1500);   // LISTEN ligado

        await MarinaRepositorio.ProporAsync(pc, Tirar(t, 0), new QuemPediu("pc", "clique"));
        await MarinaRepositorio.ProporAsync(celular, Tirar(t, 1), new QuemPediu("celular", "voz"));
        await Esperar(() => chegou.Any(m => m.Tabela == "marina_historico" && m.Estacao == celular.Estacao));

        Assert.Contains(chegou, m => m.Tabela == "marina_propostas" && m.Estacao == celular.Estacao);
        Assert.Contains(chegou, m => m.Tabela == "marina_historico" && m.Estacao == celular.Estacao);
        Assert.DoesNotContain(chegou, m => m.Estacao == pc.Estacao);   // a própria tela já está atualizada
    }

    [FatoBanco]
    public async Task Decidir_o_que_mudou_em_outro_computador_nao_grava_e_avisa()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        var recepcao = Computador("RECEPCAO-TESTE");
        await MarinaRepositorio.ProporAsync(B, Tirar(t, 1), new QuemPediu("pc", "voz"));
        var vista = Assert.Single(await MarinaRepositorio.PendentesAsync(B, t.Laudo));

        // na recepção, a sugestão é editada depois que a Doutora a viu
        await MarinaRepositorio.EditarAsync(recepcao, vista.Id, vista.VersaoLinha, new LinhaNova("Texto da recepção."), new QuemPediu("pc", "clique"));

        await Assert.ThrowsAsync<ConflitoEdicaoException>(() =>
            MarinaRepositorio.DecidirAsync(B, t.Laudo, new Dictionary<long, int> { [vista.Id] = vista.VersaoLinha }, confirmar: true, new QuemPediu("pc", "clique")));
        Assert.Equal(3, (await LaudoRepositorio.LerAsync(B, t.Laudo))!.Estruturas[0].Linhas.Count(l => !l.Removida));

        // pela Marina (ponte): o mesmo conflito, com o aviso padrão
        var r = (JsonObject)JsonNode.Parse(await new PonteMarina(B).ExecutarAsync(t.Laudo,
            $$$"""{"ids":{"p1":[{{{vista.Id}}},{{{vista.VersaoLinha}}}]},"ops":[{"op":"decidir","acao":"confirmar","js":["p1"],"quem":{"onde":"pc","origem":"voz"}}]}"""))!;
        Assert.True(r["erro"]!["conflito"]!.GetValue<bool>());
        Assert.Equal(PonteMarina.ConflitoSugestao, r["erro"]!["msg"]!.GetValue<string>());
        Assert.Equal("Texto da recepção.", Assert.Single(await MarinaRepositorio.PendentesAsync(B, t.Laudo)).Nova!.Texto);
    }
}
