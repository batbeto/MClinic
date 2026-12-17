using Econcenter.Core.Dominio;
using Econcenter.Core.Laudo;
using Econcenter.Dados;
using Econcenter.Dados.Repositorios;

namespace Econcenter.Testes;

/// <summary>Fase 3: laudo estruturado no PostgreSQL (econcenter_teste, como econcenter_app).</summary>
[Collection("banco")]
public class Fase3LaudoBancoTestes
{
    private static BancoEconcenter B => BancoTeste.Banco;

    [FatoBanco]
    public async Task Fluxo_completo_do_laudo_ate_finalizar()
    {
        var (pac, at, ae) = await LaudoEstruturadoBancoTestes.CriarAtendimento(DateTime.Now, "aguardando", "Abdome total", 180m);

        // Abrir cria do modelo padrão do Abdome total, com as linhas opcionais desmarcadas
        var aberto = await LaudoRepositorio.AbrirAsync(B, ae, 0);
        Assert.Null(aberto.TravadoPor);
        var l = aberto.Laudo;
        Assert.StartsWith("LD-", l.Codigo);
        Assert.True(l.Estruturas.Count > 3);
        Assert.NotNull(l.ModeloId);
        Assert.Contains(l.Estruturas.SelectMany(e => e.Linhas), x => x.ModeloLinhaId is not null);
        var opcionaisModelo = l.Estruturas.SelectMany(e => e.Linhas).Count(x => !x.Impressa);

        // Outro computador: a trava mostra quem está com o laudo
        await using (var outro = new BancoEconcenter(BancoTesteCs(), "OUTRO-PC"))
        {
            outro.DefinirUsuario(0);
            var visto = await LaudoRepositorio.AbrirAsync(outro, ae, 0);
            Assert.Contains("TESTES", visto.TravadoPor);
        }

        // Editar: preencher um campo, desligar uma linha, consideração e linha digitada, estrutura adicional
        var comCampo = l.Estruturas.SelectMany(e => e.Linhas).FirstOrDefault(x => x.Campos.Count > 0);
        if (comCampo is not null) comCampo.Valores[comCampo.Campos[0].Chave] = "12,5";
        l.Estruturas[0].Linhas[0].Impressa = false;
        l.Estruturas[0].Linhas.Add(new LinhaLaudoEdicao { Tipo = TipoLinha.Consideracao, Texto = "observar   lobo direito" });
        l.Soltas.Add(new LinhaLaudoEdicao { Posicao = PosicaoLinha.AntesConclusao, Tipo = TipoLinha.Consideracao, Texto = "paciente em jejum" });
        l.Estruturas.Add(new EstruturaLaudoEdicao { Nome = "Apêndice teste", Adicional = true, Linhas = [new() { Tipo = TipoLinha.Manual, Texto = "sem alterações" }] });
        var removida = new LinhaLaudoEdicao { Tipo = TipoLinha.Manual, Texto = "incluída por engano", Removida = true };
        l.Estruturas[1].Linhas.Add(removida);
        l.Conclusao = "esteatose hepática leve";
        var v = await LaudoRepositorio.SalvarAsync(B, l);

        // Ler de novo: igual ao que foi salvo (removida não volta)
        var relido = (await LaudoRepositorio.LerAsync(B, l.Id))!;
        Assert.Equal(v, relido.VersaoLinha);
        Assert.False(relido.Estruturas[0].Linhas[0].Impressa);
        Assert.Contains(relido.Estruturas, e => e.Adicional && e.Nome == "Apêndice teste");
        Assert.DoesNotContain(relido.Estruturas.SelectMany(e => e.Linhas), x => x.Texto == "incluída por engano");
        if (comCampo is not null) Assert.Contains(relido.Estruturas.SelectMany(e => e.Linhas), x => x.Valores.Values.Contains("12,5"));
        Assert.Equal(opcionaisModelo + 1, relido.Estruturas.SelectMany(e => e.Linhas).Count(x => !x.Impressa));

        // Salvar com a versão velha → conflito
        l.VersaoLinha = v - 1;
        await Assert.ThrowsAsync<ConflitoEdicaoException>(() => LaudoRepositorio.SalvarAsync(B, l));

        // Pronto: texto final guardado em laudo_versoes e o atendimento vai para Laudo
        await LaudoRepositorio.MarcarProntoAsync(B, relido);
        var texto = relido.TextoFinal();
        Assert.Contains("Observar lobo direito.", texto);
        Assert.Contains("Paciente em jejum.", texto);
        Assert.Contains("Esteatose hepática leve.", texto);
        Assert.Equal(StatusAtendimento.Laudo, (await AgendaRepositorio.ObterAsync(B, at))!.Status);
        await Assert.ThrowsAsync<RegraNegocioException>(() => LaudoRepositorio.SalvarAsync(B, relido));   // pronto não se edita

        // Reabrir e marcar pronto de novo → duas versões "pronto"
        await LaudoRepositorio.ReabrirAsync(B, relido, podeRetificar: false, "Corrigir a medida do rim");
        await LaudoRepositorio.MarcarProntoAsync(B, relido);

        // Médica: enviar e assinar → Finalizou; aparece nos anteriores do paciente
        await LaudoRepositorio.EnviarParaMedicaAsync(B, at);
        await LaudoRepositorio.AssinarAsync(B, at);
        Assert.Equal(StatusAtendimento.Finalizado, (await AgendaRepositorio.ObterAsync(B, at))!.Status);
        var anteriores = await LaudoRepositorio.AnterioresAsync(B, pac, null);
        Assert.Contains(anteriores, a => a.LaudoId == l.Id && a.Texto.Contains("Esteatose hepática leve."));

        var final = (await LaudoRepositorio.LerAsync(B, l.Id))!;
        await Assert.ThrowsAsync<RegraNegocioException>(() => LaudoRepositorio.ReabrirAsync(B, final, podeRetificar: false, "Retificar a conclusão"));

        // Finalizou sai da fila (fica em "Finalizados hoje")
        Assert.DoesNotContain(StatusAtendimento.Finalizado, StatusAtendimento.NaFilaDeLaudos);
        Assert.Contains(await FilaLaudosRepositorio.HojeAsync(B, DateOnly.FromDateTime(DateTime.Today)),
                        f => f.AtendimentoId == at && f.Status == StatusAtendimento.Finalizado);

        // Retificar: quem pode reabre o assinado → atendimento volta para Laudo; assinar de novo → Finalizou
        await LaudoRepositorio.ReabrirAsync(B, final, podeRetificar: true, "Retificar a conclusão");
        Assert.Equal(StatusAtendimento.Laudo, (await AgendaRepositorio.ObterAsync(B, at))!.Status);
        Assert.Equal(at, await LaudoRepositorio.AtendimentoDoExameAsync(B, ae));
        final.Conclusao = "esteatose hepática moderada";
        await LaudoRepositorio.SalvarAsync(B, final);
        await LaudoRepositorio.MarcarProntoAsync(B, final);
        await LaudoRepositorio.AssinarAsync(B, at);
        Assert.Equal(StatusAtendimento.Finalizado, (await AgendaRepositorio.ObterAsync(B, at))!.Status);
        long versoes;
        await using (var con = await B.AbrirAsync())
        await using (var c = new Npgsql.NpgsqlCommand("SELECT count(*) FROM econ.laudo_versoes WHERE laudo_id = @l AND motivo = 'assinado'", con))
        {
            c.Parameters.AddWithValue("l", l.Id);
            versoes = (long)(await c.ExecuteScalarAsync())!;
        }
        Assert.Equal(2, versoes);   // o texto assinado antes da retificação continua guardado
        await LaudoRepositorio.LiberarAsync(B, l.Id);
    }

    [FatoBanco]
    public async Task Enviar_para_medica_exige_todos_os_laudos_prontos()
    {
        var (_, at, ae) = await LaudoEstruturadoBancoTestes.CriarAtendimento(DateTime.Now, "atendendo", "Tireoide", 200m);
        await LaudoRepositorio.AbrirAsync(B, ae, 0);
        var ex = await Assert.ThrowsAsync<RegraNegocioException>(() => LaudoRepositorio.EnviarParaMedicaAsync(B, at));
        Assert.Contains("Falta 1 laudo", ex.Message);
    }

    [FatoBanco]
    public async Task Trocar_modelo_marca_o_anterior_como_removido()
    {
        var (_, _, ae) = await LaudoEstruturadoBancoTestes.CriarAtendimento(DateTime.Now, "aguardando", "Mamas e regiões axilares", 160m);
        var l = (await LaudoRepositorio.AbrirAsync(B, ae, 0)).Laudo;
        var modelos = await LaudoModelosRepositorio.ModelosDoExameAsync(B, l.ExameId!.Value);
        var outro = modelos.First(m => m.Id != l.ModeloId);
        var trocado = await LaudoRepositorio.TrocarModeloAsync(B, l, outro.Id);
        Assert.Equal(outro.Id, trocado.ModeloId);
        var esperado = (await LaudoModelosRepositorio.ModeloAsync(B, outro.Id))!.Estruturas.Count;
        Assert.Equal(esperado, trocado.Estruturas.Count);
    }

    [FatoBanco]
    public async Task Desfazer_comecar_volta_para_aguardando_com_a_hora_da_chegada()
    {
        var (_, at, _) = await LaudoEstruturadoBancoTestes.CriarAtendimento(DateTime.Now, "aguardando", "Tireoide", 200m);
        var hoje = DateOnly.FromDateTime(DateTime.Today);
        var chegou = (await FilaLaudosRepositorio.HojeAsync(B, hoje)).Single(f => f.AtendimentoId == at).ChegouEm;
        Assert.NotNull(chegou);
        await Task.Delay(1100);

        Assert.True(await AgendaRepositorio.AvancarAsync(B, at, StatusAtendimento.Atendendo));
        Assert.True(await AgendaRepositorio.DesfazerComecarAsync(B, at, chegou));

        var item = (await FilaLaudosRepositorio.HojeAsync(B, hoje)).Single(f => f.AtendimentoId == at);
        Assert.Equal(StatusAtendimento.Aguardando, item.Status);
        Assert.Equal(chegou!.Value, item.ChegouEm!.Value, TimeSpan.FromMilliseconds(1));

        // Já está Aguardando: não há o que desfazer
        Assert.False(await AgendaRepositorio.DesfazerComecarAsync(B, at, chegou));
    }

    private static string BancoTesteCs() => BancoTeste.StringConexao;
}
