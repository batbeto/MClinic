using Econcenter.Core.Dominio;
using Econcenter.Dados;
using Econcenter.Dados.Repositorios;
using Npgsql;

namespace Econcenter.Testes;

public class StatusAtendimentoTestes
{
    [Fact]
    public void Dois_grupos_com_os_nomes_aprovados()
    {
        Assert.Equal(["Agendado", "Confirmado", "Sem resposta", "Cancelado"], StatusAtendimento.Confirmacao.Select(s => s.Rotulo));
        Assert.Equal(["Aguardando", "Atendendo", "Laudo", "Finalizou"], StatusAtendimento.Atendimento.Select(s => s.Rotulo));
        Assert.Equal("finalizado", StatusAtendimento.Finalizado);
        Assert.DoesNotContain(StatusAtendimento.Todos, s => s.Valor == StatusAtendimento.Cancelado);   // cancelar tem botão próprio
    }

    [Theory]
    [InlineData("aguardando", "atendendo", true)]
    [InlineData("laudo", "atendendo", false)]
    [InlineData("finalizado", "laudo", false)]
    [InlineData("confirmado", "atendendo", true)]
    [InlineData("cancelado", "atendendo", false)]
    [InlineData("faltou", "finalizado", false)]
    public void Avanco_automatico_so_vai_para_a_frente(string atual, string novo, bool pode) =>
        Assert.Equal(pode, StatusAtendimento.PodeAvancar(atual, novo));

    [Fact]
    public void Convenio_nao_registra_pagamento_no_balcao()
    {
        Assert.True(StatusAtendimento.PodeRegistrarPagamento("particular", StatusAtendimento.Aguardando));
        Assert.False(StatusAtendimento.PodeRegistrarPagamento("convenio", StatusAtendimento.Aguardando));
        Assert.False(StatusAtendimento.PodeRegistrarPagamento("particular", StatusAtendimento.Cancelado));
    }

    [Fact]
    public void Fila_de_laudos_usa_os_status_do_atendimento_menos_finalizou() =>
        Assert.Equal(StatusAtendimento.Atendimento.Select(s => s.Valor).Where(s => s != StatusAtendimento.Finalizado), StatusAtendimento.NaFilaDeLaudos);
}

public class AgendaRegrasTestes
{
    private static TimeOnly H(int h, int m = 0) => new(h, m);

    [Fact]
    public void Horarios_de_20_em_20_com_plantao_e_fechado()
    {
        var blocos = new[] { new BlocoHorario(4, H(13), H(14)) };
        Assert.Equal([H(13), H(13, 20), H(13, 40)], RegrasAgenda.Horarios(blocos, []));
        Assert.Contains(H(8), RegrasAgenda.Horarios([], [(TiposExcecao.Urgencia, H(8), H(9))]));
        Assert.Empty(RegrasAgenda.Horarios(blocos, [(TiposExcecao.Fechado, null, null)]));
    }

    [Fact]
    public void Varios_no_mesmo_horario_e_encaixe_fora_do_expediente()
    {
        var linhas = RegrasAgenda.Linhas([H(13), H(13, 20)],
            [new(1, H(13)), new(2, H(13, 10)), new(3, H(18, 30))]);
        Assert.Equal([1L, 2L], linhas[0].Atendimentos);
        Assert.Equal("+ Marcar mais alguém às 13:00", linhas[0].RotuloMarcar);
        Assert.Equal("+ Livre — marcar", linhas[1].RotuloMarcar);
        Assert.False(linhas[^1].Livre);
        Assert.Equal(H(18, 30), linhas[^1].Hora);
    }

    [Fact]
    public void Paciente_novo_precisa_de_nome_e_whatsapp()
    {
        (long?, string?)[] ex = [(1, null)];
        Assert.NotNull(RegrasAgenda.ValidarMarcacao(true, null, "Ana", "", ex, "particular", null));
        Assert.NotNull(RegrasAgenda.ValidarMarcacao(true, null, "Ana", "123", ex, "particular", null));
        Assert.Null(RegrasAgenda.ValidarMarcacao(true, null, "Ana", "(84) 9 9999-0000", ex, "particular", null));
        Assert.NotNull(RegrasAgenda.ValidarMarcacao(false, null, null, null, ex, "particular", null));
        Assert.NotNull(RegrasAgenda.ValidarMarcacao(false, 3, null, null, [], "particular", null));
        Assert.NotNull(RegrasAgenda.ValidarMarcacao(false, 3, null, null, [(null, " ")], "particular", null));
        Assert.NotNull(RegrasAgenda.ValidarMarcacao(false, 3, null, null, ex, "convenio", null));
    }

    [Fact]
    public void Mesmo_telefone_pelos_8_ultimos_digitos()
    {
        Assert.True(Pessoas.MesmoTelefone("(84) 9 9999-0000", "84999990000"));
        Assert.True(Pessoas.MesmoTelefone("9999-0000", "+55 84 9 9999-0000"));
        Assert.False(Pessoas.MesmoTelefone("9999-0001", "9999-0000"));
        Assert.Equal("(84) 9 9999-0000", Pessoas.FormatarTelefone("84999990000"));
        Assert.Equal("https://wa.me/5584999990000", Pessoas.LinkWhatsapp("(84) 9 9999-0000"));
    }

    [Fact]
    public void Nomes_e_datas()
    {
        Assert.Equal("Maria das Graças Silva", Pessoas.FormatarNome("  MARIA DAS   graças silva "));
        Assert.Equal("jose araujo", Pessoas.NomeNormalizado("José  Araújo"));
        Assert.True(Pessoas.TentarLerData("14/03/1995", out var d));
        Assert.Equal(31, Pessoas.Idade(d, new DateOnly(2026, 11, 27)));
        Assert.False(Pessoas.TentarLerData("31/02/2000", out _));
    }

    [Fact]
    public void Duracao_estimada_conta_avulso_como_20() => Assert.Equal(60, RegrasAgenda.DuracaoEstimada([40, null]));
}

/// <summary>Fase 2 + V007 no PostgreSQL (econcenter_teste, como econcenter_app).</summary>
[Collection("banco")]
public class Fase2BancoTestes
{
    private static BancoEconcenter B => BancoTeste.Banco;
    private static string Unico(string p) => $"{p} {Guid.NewGuid():N}"[..(p.Length + 9)];
    private static string TelefoneUnico() => "84" + Random.Shared.NextInt64(900_000_000, 999_999_999);
    private static async Task<long> ExameId(string nome)
    {
        await using var con = await B.AbrirAsync();
        await using var c = new NpgsqlCommand("SELECT id FROM econ.exames WHERE nome = @n AND ativo ORDER BY id LIMIT 1", con);
        c.Parameters.AddWithValue("n", nome);
        return (long)(await c.ExecuteScalarAsync())!;
    }

    private static MarcacaoEdicao NovoPaciente(string nome, string tel, DateTime quando, params ExameEscolhido[] exames) => new()
    {
        PacienteNovo = true, NovoNome = nome, NovoTelefone = tel, DataHora = quando, Exames = [.. exames],
    };

    [FatoBanco]
    public async Task Paciente_novo_cria_PAC_e_AT_na_mesma_transacao()
    {
        var tel = TelefoneUnico();
        var nome = Unico("maria teste");
        var r = await AgendaRepositorio.MarcarAsync(B, NovoPaciente(nome, tel, DateTime.Today.AddDays(1).AddHours(14),
            new ExameEscolhido(await ExameId("Abdome total")), new ExameEscolhido(null, Unico("partes moles"))));
        Assert.True(r.PacienteCriado);
        Assert.StartsWith("PAC-", r.PacienteCodigo);
        Assert.StartsWith("AT-", r.AtendimentoCodigo);

        var at = (await AgendaRepositorio.ObterAsync(B, r.AtendimentoId))!;
        Assert.Equal(2, at.Exames.Count);
        Assert.True(at.Exames[1].Avulso);   // exame digitado no balcão
        Assert.Equal(StatusAtendimento.Agendado, at.Status);
        Assert.StartsWith("Maria Teste", at.PacienteNome);

        // Telefone já cadastrado sugere o existente ("É esta pessoa?")
        var parecidos = await PacientesRepositorio.ParecidosAsync(B, "Outro Nome Qualquer", "(" + tel[..2] + ") " + tel[2..]);
        Assert.Contains(parecidos, p => p.Id == r.PacienteId);
        Assert.Contains(await PacientesRepositorio.ParecidosAsync(B, at.PacienteNome.ToUpperInvariant(), null), p => p.Id == r.PacienteId);
        Assert.Contains(await PacientesRepositorio.BuscarAsync(B, r.PacienteCodigo.ToLowerInvariant()), p => p.Id == r.PacienteId);
    }

    [FatoBanco]
    public async Task Erro_no_atendimento_nao_deixa_paciente_orfao()
    {
        var nome = Unico("orfao teste");
        await Assert.ThrowsAnyAsync<Exception>(() => AgendaRepositorio.MarcarAsync(B,
            NovoPaciente(nome, TelefoneUnico(), DateTime.Now, new ExameEscolhido(-99))));   // exame inexistente → FK falha
        Assert.Empty(await PacientesRepositorio.BuscarAsync(B, nome));
    }

    [FatoBanco]
    public async Task Editar_cancelar_desfazer_e_historico()
    {
        var r = await AgendaRepositorio.MarcarAsync(B, NovoPaciente(Unico("Hist"), TelefoneUnico(), DateTime.Today.AddDays(2).AddHours(13),
            new ExameEscolhido(await ExameId("Tireoide"))));
        var at = (await AgendaRepositorio.ObterAsync(B, r.AtendimentoId))!;

        // Muda a hora e troca o exame
        var v = await AgendaRepositorio.AlterarAsync(B, new MarcacaoEdicao
        {
            Id = at.Id, VersaoLinha = at.VersaoLinha, PacienteId = at.PacienteId, DataHora = at.DataHora.AddMinutes(40),
            Exames = [new ExameEscolhido(await ExameId("Abdome total"))],
        });
        at = (await AgendaRepositorio.ObterAsync(B, r.AtendimentoId))!;
        Assert.Equal("Abdome total", at.Exames.Single().Nome);
        Assert.Equal(2, at.Exames.Single().Numero);   // o exame tirado fica desativado, não apagado

        // Versão velha → conflito
        await Assert.ThrowsAsync<ConflitoEdicaoException>(() => AgendaRepositorio.MudarStatusAsync(B, at.Id, v - 1, StatusAtendimento.Confirmado));

        var (vc, antes) = await AgendaRepositorio.CancelarAsync(B, at.Id, v);
        Assert.Equal(StatusAtendimento.Agendado, antes);
        Assert.DoesNotContain(await AgendaRepositorio.PeriodoAsync(B, DateOnly.FromDateTime(at.DataHora), DateOnly.FromDateTime(at.DataHora)), x => x.Id == at.Id);
        await AgendaRepositorio.DesfazerCancelamentoAsync(B, at.Id, vc, antes);
        Assert.Contains(await AgendaRepositorio.PeriodoAsync(B, DateOnly.FromDateTime(at.DataHora), DateOnly.FromDateTime(at.DataHora)), x => x.Id == at.Id);

        var h = await AgendaRepositorio.HistoricoAsync(B, at.Id);
        Assert.Contains(h, x => x.Texto.Contains("marcou"));
        Assert.Contains(h, x => x.Texto.Contains("cancelou"));
        Assert.Contains(h, x => x.Texto.Contains("desfez o cancelamento"));
    }

    [FatoBanco]
    public async Task Status_so_avanca_sozinho_e_laudo_move_o_atendimento()
    {
        var (_, at, ae) = await LaudoEstruturadoBancoTestes.CriarAtendimento(DateTime.Now, "aguardando", "Abdome total", 180m);
        Assert.True(await AgendaRepositorio.AvancarAsync(B, at, StatusAtendimento.Atendendo));
        Assert.False(await AgendaRepositorio.AvancarAsync(B, at, StatusAtendimento.Aguardando));   // nunca volta
        Assert.Contains(await FilaLaudosRepositorio.HojeAsync(B, DateOnly.FromDateTime(DateTime.Today)), f => f.AtendimentoId == at && f.Status == StatusAtendimento.Atendendo);

        // Laudo pronto → Laudo; assinado (único exame) → Finalizou
        await using var con = await B.AbrirAsync();
        // (V014: laudo novo começa em rascunho; V015: a situação só muda pela função do banco)
        await using (var c = new NpgsqlCommand("INSERT INTO econ.laudos (atendimento_exame_id) VALUES (@ae); SELECT econ.laudo_mudar_situacao(id, 'pronto') FROM econ.laudos WHERE atendimento_exame_id = @ae", con))
        {
            c.Parameters.AddWithValue("ae", ae);
            await c.ExecuteNonQueryAsync();
        }
        Assert.Equal(StatusAtendimento.Laudo, (await AgendaRepositorio.ObterAsync(B, at))!.Status);
        await using (var c = new NpgsqlCommand("SELECT econ.laudo_mudar_situacao(id, 'assinado') FROM econ.laudos WHERE atendimento_exame_id = @ae", con))
        {
            c.Parameters.AddWithValue("ae", ae);
            await c.ExecuteNonQueryAsync();
        }
        var fim = (await AgendaRepositorio.ObterAsync(B, at))!;
        Assert.Equal(StatusAtendimento.Finalizado, fim.Status);
        Assert.Contains(await AgendaRepositorio.HistoricoAsync(B, at), x => x.Texto.Contains("Finalizou"));

        // Cancelado não anda sozinho
        var (_, at2, _) = await LaudoEstruturadoBancoTestes.CriarAtendimento(DateTime.Now, "cancelado", "Tireoide", 200m);
        Assert.False(await AgendaRepositorio.AvancarAsync(B, at2, StatusAtendimento.Atendendo));
    }

    [FatoBanco]
    public async Task Recebido_so_conta_finalizado_e_pago_avisa_pendente()
    {
        var dia = DateOnly.FromDateTime(DateTime.Today);
        var formas = await FormasPagamentoRepositorio.ListarAsync(B, soDisponiveis: true);
        Assert.Contains(formas, f => f.Nome == "Pix");
        var pix = formas.First(f => f.Nome == "Pix");

        var antes = await InicioRepositorio.ResumoAsync(B, dia);
        var (_, fin, _) = await LaudoEstruturadoBancoTestes.CriarAtendimento(DateTime.Now, "finalizado", "Abdome total", 180m);
        var (_, aguardando, _) = await LaudoEstruturadoBancoTestes.CriarAtendimento(DateTime.Now, "aguardando", "Tireoide", 200m);
        await PagamentosRepositorio.RegistrarAsync(B, fin, pix.Id, "180,00");
        var pend = await PagamentosRepositorio.RegistrarAsync(B, aguardando, pix.Id, "200");

        var depois = await InicioRepositorio.ResumoAsync(B, dia);
        Assert.Equal(antes.Recebido + 180m, depois.Recebido);   // o pago e ainda não finalizado não entra
        Assert.Contains(depois.PagoNaoFinalizado, x => x.Valor == 200m);
        Assert.Contains(depois.Aguardando, n => n.Length > 0);

        // Desfazer pagamento tira do aviso
        await PagamentosRepositorio.DesfazerAsync(B, pend, 1);
        Assert.Equal(depois.PagoNaoFinalizado.Count - 1, (await InicioRepositorio.ResumoAsync(B, dia)).PagoNaoFinalizado.Count);

        await Assert.ThrowsAsync<RegraNegocioException>(() => PagamentosRepositorio.RegistrarAsync(B, fin, pix.Id, "0"));
    }

    [FatoBanco]
    public async Task Convenio_nao_registra_pagamento()
    {
        await using var con = await B.AbrirAsync();
        long convenio;
        await using (var c = new NpgsqlCommand("INSERT INTO econ.convenios (nome) VALUES (@n) RETURNING id", con))
        {
            c.Parameters.AddWithValue("n", Unico("Convênio"));
            convenio = (long)(await c.ExecuteScalarAsync())!;
        }
        var r = await AgendaRepositorio.MarcarAsync(B, new MarcacaoEdicao
        {
            PacienteNovo = true, NovoNome = Unico("Conv"), NovoTelefone = TelefoneUnico(), DataHora = DateTime.Now,
            Exames = [new ExameEscolhido(await ExameId("Tireoide"))], FormaPagamento = "convenio", ConvenioId = convenio,
        });
        var pix = (await FormasPagamentoRepositorio.ListarAsync(B, true)).First();
        var ex = await Assert.ThrowsAsync<RegraNegocioException>(() => PagamentosRepositorio.RegistrarAsync(B, r.AtendimentoId, pix.Id, "10"));
        Assert.Contains("cobrado depois", ex.Message);
    }

    [FatoBanco]
    public async Task Formas_de_pagamento_adicionar_desativar_mover_remover()
    {
        var nome = Unico("Forma");
        var id = await FormasPagamentoRepositorio.AdicionarAsync(B, "  " + nome + "  ");
        await Assert.ThrowsAsync<RegraNegocioException>(() => FormasPagamentoRepositorio.AdicionarAsync(B, nome.ToUpperInvariant()));
        var f = (await FormasPagamentoRepositorio.ListarAsync(B)).Single(x => x.Id == id);
        Assert.Equal(nome, f.Nome);

        // Desativar: some da Agenda, mas continua na lista
        var v = await FormasPagamentoRepositorio.DisponivelAsync(B, id, f.VersaoLinha, false);
        Assert.DoesNotContain(await FormasPagamentoRepositorio.ListarAsync(B, soDisponiveis: true), x => x.Id == id);
        var (_, at, _) = await LaudoEstruturadoBancoTestes.CriarAtendimento(DateTime.Now, "aguardando", "Tireoide", 200m);
        await Assert.ThrowsAsync<RegraNegocioException>(() => PagamentosRepositorio.RegistrarAsync(B, at, id, "10"));
        v = await FormasPagamentoRepositorio.DisponivelAsync(B, id, v, true);

        // Mover para cima
        var antes = (await FormasPagamentoRepositorio.ListarAsync(B)).Select(x => x.Id).ToList();
        await FormasPagamentoRepositorio.MoverAsync(B, id, -1);
        var depois = (await FormasPagamentoRepositorio.ListarAsync(B)).Select(x => x.Id).ToList();
        Assert.Equal(antes.IndexOf(id) - 1, depois.IndexOf(id));

        // Remover = ativo false; restaurar (Desfazer)
        f = (await FormasPagamentoRepositorio.ListarAsync(B)).Single(x => x.Id == id);
        v = await FormasPagamentoRepositorio.RemoverAsync(B, f, remover: true);
        Assert.DoesNotContain(await FormasPagamentoRepositorio.ListarAsync(B), x => x.Id == id);
        await FormasPagamentoRepositorio.RemoverAsync(B, f with { VersaoLinha = v }, remover: false);
        Assert.Contains(await FormasPagamentoRepositorio.ListarAsync(B), x => x.Id == id);
    }

    [FatoBanco]
    public async Task Pacientes_lista_com_historico_e_laudo_guardado()
    {
        var r = await AgendaRepositorio.MarcarAsync(B, NovoPaciente(Unico("Lista"), TelefoneUnico(), DateTime.Today.AddHours(9),
            new ExameEscolhido(await ExameId("Tireoide"))));
        var tireoide = await ExameId("Tireoide");
        var l = await PacientesRepositorio.ListarAsync(B, new FiltroPacientes { Texto = r.PacienteCodigo, ExameId = tireoide });
        var linha = l.Single();
        Assert.True(linha.Historico.Single().BateComFiltro);
        var laudo = await PacientesRepositorio.LaudoAsync(B, linha.Historico[0].AtendimentoExameId);
        Assert.Null(laudo!.Texto);   // ainda não foi feito

        var p = (await PacientesRepositorio.ObterAsync(B, r.PacienteId))!.Value.Dados;
        p.Cpf = "123";
        await Assert.ThrowsAsync<RegraNegocioException>(() => PacientesRepositorio.SalvarAsync(B, p));
        p.Cpf = null;
        p.Cidade = "Caicó";
        await PacientesRepositorio.SalvarAsync(B, p);
        await Assert.ThrowsAsync<ConflitoEdicaoException>(() => PacientesRepositorio.SalvarAsync(B, p));   // versão velha
    }

    [FatoBanco]
    public async Task Medicos_cadastro_situacao_e_contagem()
    {
        var nome = Unico("Dra Teste");
        var id = await MedicosRepositorio.SalvarAsync(B, new MedicoEdicao { Nome = nome, Telefone = "84999990000", Situacao = SituacaoMedico.Possivel });
        await Assert.ThrowsAsync<RegraNegocioException>(() => MedicosRepositorio.SalvarAsync(B, new MedicoEdicao { Nome = Unico("Sem contato") }));
        await AgendaRepositorio.MarcarAsync(B, new MarcacaoEdicao
        {
            PacienteNovo = true, NovoNome = Unico("Enc"), NovoTelefone = TelefoneUnico(), DataHora = DateTime.Now, MedicoId = id,
            Exames = [new ExameEscolhido(await ExameId("Tireoide"))],
        });
        var m = (await MedicosRepositorio.ListarAsync(B, nome, SituacaoMedico.Possivel, false)).Single();
        Assert.Equal(1, m.Pacientes);
        Assert.Equal("(84) 9 9999-0000", m.Telefone);
    }
}
