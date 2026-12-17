using Econcenter.Core.Dominio;
using Econcenter.Core.Laudo;
using Econcenter.Dados;
using Econcenter.Dados.Repositorios;
using Npgsql;

namespace Econcenter.Testes;

/// <summary>Fase 1 do plano "nota 9+" — regras puras (rodam em qualquer computador).</summary>
public class Fase1SegurancaLaudoRegrasTestes
{
    [Fact]
    public void Ciclo_so_aceita_as_mudancas_da_tabela()
    {
        var permitidas = 0;
        foreach (var de in CicloLaudo.Situacoes)
            foreach (var para in CicloLaudo.Situacoes.Where(p => p != de))
                if (CicloLaudo.PodeMudar(de, para)) permitidas++;
        Assert.Equal(9, permitidas);
        Assert.False(CicloLaudo.PodeMudar(CicloLaudo.Rascunho, CicloLaudo.Assinado));   // pular o "pronto" não pode
        Assert.False(CicloLaudo.PodeMudar(CicloLaudo.Entregue, CicloLaudo.Assinado));
        Assert.True(CicloLaudo.PodeMudar(CicloLaudo.ComMedica, CicloLaudo.Rascunho));    // devolver
    }

    [Fact]
    public void Retificar_exige_permissao_e_conteudo_so_muda_em_elaboracao()
    {
        Assert.Throws<RegraNegocioException>(() => CicloLaudo.Exigir(CicloLaudo.Assinado, CicloLaudo.Rascunho));
        CicloLaudo.Exigir(CicloLaudo.Assinado, CicloLaudo.Rascunho, podeRetificar: true);
        CicloLaudo.Exigir(CicloLaudo.Pronto, CicloLaudo.Rascunho);
        Assert.Throws<RegraNegocioException>(() => CicloLaudo.Exigir(CicloLaudo.Rascunho, CicloLaudo.Entregue));
        Assert.True(CicloLaudo.ConteudoEditavel(CicloLaudo.Rascunho));
        Assert.All(CicloLaudo.Situacoes.Skip(1), s => Assert.False(CicloLaudo.ConteudoEditavel(s)));
    }

    [Fact]
    public void Termos_criticos_destacam_lado_negacao_e_medida()
    {
        var t = TermosCriticos.Encontrar("Rim esquerdo sem dilatação, medindo 10,2 x 4,5 cm. Não há cálculos.");
        Assert.Contains(t, x => x.Tipo == TipoTermoCritico.Lado && x.Texto == "esquerdo");
        Assert.Contains(t, x => x.Tipo == TipoTermoCritico.Negacao && x.Texto == "sem");
        Assert.Contains(t, x => x.Tipo == TipoTermoCritico.Negacao && x.Texto == "Não");
        Assert.Contains(t, x => x.Tipo == TipoTermoCritico.Medida && x.Texto == "10,2 x 4,5 cm");
        Assert.Equal(t.OrderBy(x => x.Inicio), t);
        Assert.Empty(TermosCriticos.Encontrar("Fígado de forma e tamanho normais."));
        Assert.Equal("ambos", TermosCriticos.Lado("Rins bilaterais tópicos."));
        Assert.Equal("ambos", TermosCriticos.Lado("Rim direito e rim esquerdo normais."));
        Assert.Null(TermosCriticos.Lado("Baço normal."));
    }

    [Fact]
    public void Conferencia_pega_lado_trocado_frase_repetida_e_conclusao_sem_lado()
    {
        var alertas = ConferenciaLaudo.Conferir(
        [
            new("Rim direito", ["Rim de forma normal.", "Cisto simples no terço médio do rim esquerdo."]),
            new("Fígado", ["Ecotextura homogênea.", "Ecotextura homogênea."]),
        ], "Nódulo no rim esquerdo.");
        Assert.Contains(alertas, a => a.Tipo == TipoAlertaConferencia.LadoTrocado && a.Estrutura == "Rim direito");
        Assert.Contains(alertas, a => a.Tipo == TipoAlertaConferencia.FraseRepetida && a.Estrutura == "Fígado");
        Assert.DoesNotContain(alertas, a => a.Tipo == TipoAlertaConferencia.ConclusaoLadoSemEstrutura);   // a linha cita o esquerdo

        var conclusao = ConferenciaLaudo.Conferir([new("Rim direito", ["Rim de forma normal."])], "Litíase no rim esquerdo.");
        Assert.Single(conclusao, a => a.Tipo == TipoAlertaConferencia.ConclusaoLadoSemEstrutura);

        Assert.Empty(ConferenciaLaudo.Conferir(
            [new("Rim direito", ["Rim direito tópico.", "Sem dilatação."]), new("Rim esquerdo", ["Rim esquerdo tópico."])],
            "Rins sem alterações."));
    }

    [Theory]
    [InlineData("Maria José da Silva", "MARIA JOSE SILVA", "mesmo nome")]
    [InlineData("Maria Aparecida Souza", "Maria Souza", "mesmo primeiro e último nome")]
    [InlineData("Josefa Medeiros", "Josefa Medeiras", "nomes quase iguais")]
    [InlineData("João Silva", "Pedro Alves", null)]
    [InlineData("Ana Lima", "Ana Luz", null)]
    public void Nomes_parecidos(string a, string b, string? motivo) => Assert.Equal(motivo, NomesParecidos.Motivo(a, b));

    [Fact]
    public void Pares_de_nomes_parecidos_do_dia()
    {
        var pares = NomesParecidos.Pares([(1, "Francisca das Chagas"), (2, "Pedro Alves"), (3, "FRANCISCA CHAGAS"), (1, "Francisca das Chagas")]);
        var par = Assert.Single(pares);
        Assert.Equal((1L, 3L), (par.IdA, par.IdB));
    }
}

/// <summary>Fase 1 — o que o BANCO garante sozinho (V014), mesmo que alguém grave direto: F09, F13 e o ciclo.</summary>
public class Fase1SegurancaLaudoBancoTestes
{
    private static BancoEconcenter B => BancoTeste.Banco;
    private static Task<long> Longo(string sql, params (string, object?)[] p) => LaudoDeTeste.LongoAsync(B, sql, p);
    private static Task<object?> Executar(string sql, params (string, object?)[] p) => LaudoDeTeste.ExecutarAsync(B, sql, p);

    private static async Task<PostgresException> Falha(string sql, params (string, object?)[] p) =>
        await Assert.ThrowsAsync<PostgresException>(() => Executar(sql, p));

    private static async Task<(long Paciente, long Atendimento, long Exame)> AtendimentoAsync(string nome)
    {
        var pac = await Longo("INSERT INTO econ.pacientes (nome) VALUES (@n) RETURNING id", ("n", nome + " " + Guid.NewGuid().ToString("N")[..6]));
        var at = await Longo("INSERT INTO econ.atendimentos (paciente_id, data_hora) VALUES (@p, now()) RETURNING id", ("p", pac));
        var ex = await Longo("INSERT INTO econ.atendimento_exames (atendimento_id, numero, exame_avulso_nome) VALUES (@a, 1, 'Abdome') RETURNING id", ("a", at));
        return (pac, at, ex);
    }

    [FatoBanco]
    public async Task Cadeia_completa_sozinha_e_tem_id_publico()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        Assert.Equal(1L, await Longo("""
            SELECT count(*) FROM econ.laudos l JOIN econ.atendimento_exames ae ON ae.id = l.atendimento_exame_id
             WHERE l.id = @l AND l.atendimento_id = ae.atendimento_id AND l.paciente_id = ae.paciente_id AND l.id_publico IS NOT NULL
            """, ("l", t.Laudo)));
    }

    [FatoBanco]
    public async Task F13_exame_de_um_paciente_nao_vai_para_o_atendimento_de_outro()
    {
        var a = await AtendimentoAsync("Paciente A");
        var b = await AtendimentoAsync("Paciente B");
        // mover o exame de B para o atendimento de A sem trocar o paciente: recusado
        Assert.Equal("23503", (await Falha("UPDATE econ.atendimento_exames SET atendimento_id = @a, numero = 2 WHERE id = @e", ("a", a.Atendimento), ("e", b.Exame))).SqlState);
        // laudo com paciente diferente do exame: recusado
        Assert.Equal("23503", (await Falha("INSERT INTO econ.laudos (atendimento_exame_id, paciente_id) VALUES (@e, @p)", ("e", b.Exame), ("p", a.Paciente))).SqlState);
        // exame novo com o paciente errado: recusado
        Assert.Equal("23503", (await Falha("INSERT INTO econ.atendimento_exames (atendimento_id, numero, exame_avulso_nome, paciente_id) VALUES (@a, 2, 'Tireoide', @p)",
            ("a", a.Atendimento), ("p", b.Paciente))).SqlState);
    }

    [FatoBanco]
    public async Task Trocar_paciente_vale_em_elaboracao_e_trava_depois_de_pronto()
    {
        var a = await AtendimentoAsync("Trocado");
        var certo = await Longo("INSERT INTO econ.pacientes (nome) VALUES ('Paciente certo') RETURNING id");
        var laudo = await Longo("INSERT INTO econ.laudos (atendimento_exame_id) VALUES (@e) RETURNING id", ("e", a.Exame));
        // em elaboração a recepção corrige o paciente e a cadeia acompanha
        await Executar("UPDATE econ.atendimentos SET paciente_id = @p WHERE id = @a", ("p", certo), ("a", a.Atendimento));
        Assert.Equal(certo, await Longo("SELECT paciente_id FROM econ.laudos WHERE id = @l", ("l", laudo)));
        Assert.Equal(certo, await Longo("SELECT paciente_id FROM econ.atendimento_exames WHERE id = @e", ("e", a.Exame)));

        await Executar("UPDATE econ.laudos SET status = 'pronto' WHERE id = @l", ("l", laudo));
        var e1 = await Falha("UPDATE econ.atendimentos SET paciente_id = @p WHERE id = @a", ("p", a.Paciente), ("a", a.Atendimento));
        Assert.Equal(("23514", "ECON-LAU-03"), (e1.SqlState, e1.Hint));
        var e2 = await Falha("UPDATE econ.atendimento_exames SET exame_avulso_nome = 'Pélvico' WHERE id = @e", ("e", a.Exame));
        Assert.Equal("ECON-LAU-03", e2.Hint);
    }

    [FatoBanco]
    public async Task Ciclo_do_banco_igual_ao_do_app_e_recusa_pulos()
    {
        foreach (var de in CicloLaudo.Situacoes)
            foreach (var para in CicloLaudo.Situacoes.Where(p => p != de))
                Assert.Equal(CicloLaudo.PodeMudar(de, para),
                    (bool)(await Executar("SELECT econ.laudo_transicao_valida(@d, @p)", ("d", de), ("p", para)))!);

        var a = await AtendimentoAsync("Ciclo");
        Assert.Equal("ECON-LAU-02", (await Falha("INSERT INTO econ.laudos (atendimento_exame_id, status) VALUES (@e, 'assinado')", ("e", a.Exame))).Hint);
        var laudo = await Longo("INSERT INTO econ.laudos (atendimento_exame_id) VALUES (@e) RETURNING id", ("e", a.Exame));
        Assert.Equal("ECON-LAU-02", (await Falha("UPDATE econ.laudos SET status = 'assinado' WHERE id = @l", ("l", laudo))).Hint);
        await Executar("UPDATE econ.laudos SET status = 'pronto' WHERE id = @l", ("l", laudo));
        await Executar("UPDATE econ.laudos SET status = 'assinado' WHERE id = @l", ("l", laudo));
        Assert.Equal("ECON-LAU-02", (await Falha("UPDATE econ.laudos SET status = 'pronto' WHERE id = @l", ("l", laudo))).Hint);
    }

    [FatoBanco]
    public async Task F09_conteudo_travado_fora_do_rascunho_ate_reabrir()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        await Executar("UPDATE econ.laudos SET status = 'pronto', texto_final = 'TEXTO' WHERE id = @l", ("l", t.Laudo));
        Assert.Equal("ECON-LAU-04", (await Falha("UPDATE econ.laudos SET impressao_diagnostica = 'Outra coisa.' WHERE id = @l", ("l", t.Laudo))).Hint);
        Assert.Equal("ECON-LAU-04", (await Falha("UPDATE econ.laudo_linhas SET texto_final = 'mudou' WHERE id = @x", ("x", t.LinhasFigado[0]))).Hint);
        Assert.Equal("ECON-LAU-04", (await Falha("INSERT INTO econ.laudo_linhas (laudo_id, laudo_estrutura_id, texto_final, ordem) VALUES (@l, @e, 'nova', 9)",
            ("l", t.Laudo), ("e", t.Figado))).Hint);
        Assert.Equal("ECON-LAU-04", (await Falha("UPDATE econ.laudo_estruturas SET titulo_impresso = 'X' WHERE id = @e", ("e", t.Baco))).Hint);
        // o que não é conteúdo continua livre (trava "em edição" entre computadores)
        await Executar("UPDATE econ.laudos SET em_edicao_por = NULL, em_edicao_desde = NULL WHERE id = @l", ("l", t.Laudo));
        // reabriu: volta a editar
        await Executar("UPDATE econ.laudos SET status = 'rascunho' WHERE id = @l", ("l", t.Laudo));
        await Executar("UPDATE econ.laudo_linhas SET texto_final = 'mudou' WHERE id = @x", ("x", t.LinhasFigado[0]));
    }

    [FatoBanco]
    public async Task Linha_nao_aponta_para_estrutura_de_outro_laudo()
    {
        var a = await LaudoDeTeste.NovoAsync(B);
        var b = await LaudoDeTeste.NovoAsync(B);
        Assert.Equal("23503", (await Falha("UPDATE econ.laudo_linhas SET laudo_estrutura_id = @e WHERE id = @x", ("e", b.Figado), ("x", a.LinhasFigado[0]))).SqlState);
        Assert.Equal("23503", (await Falha("""
            INSERT INTO econ.marina_propostas (laudo_id, origem, tipo, estrutura_id, destino) VALUES (@l, 'pc', 'mover_estrutura', @e, 'inicio')
            """, ("l", a.Laudo), ("e", b.Figado))).SqlState);
    }

    [FatoBanco]
    public async Task Duas_pessoas_marcando_pronto_ao_mesmo_tempo_so_uma_grava()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        var pc1 = (await LaudoRepositorio.LerAsync(B, t.Laudo))!;
        var pc2 = (await LaudoRepositorio.LerAsync(B, t.Laudo))!;
        await LaudoRepositorio.MarcarProntoAsync(B, pc1);
        await Assert.ThrowsAsync<ConflitoEdicaoException>(() => LaudoRepositorio.MarcarProntoAsync(B, pc2));
        Assert.Equal(1L, await Longo("SELECT count(*) FROM econ.laudo_versoes WHERE laudo_id = @l AND motivo = 'pronto'", ("l", t.Laudo)));
    }
}
