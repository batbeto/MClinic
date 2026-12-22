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

        await Executar("SELECT econ.laudo_mudar_situacao(@l, 'pronto')", ("l", laudo));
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
        Assert.Equal("ECON-LAU-02", (await Falha("SELECT econ.laudo_mudar_situacao(@l, 'assinado')", ("l", laudo))).Hint);
        await Executar("SELECT econ.laudo_mudar_situacao(@l, 'pronto')", ("l", laudo));
        await Executar("SELECT econ.laudo_mudar_situacao(@l, 'assinado')", ("l", laudo));
        Assert.Equal("ECON-LAU-02", (await Falha("SELECT econ.laudo_mudar_situacao(@l, 'pronto')", ("l", laudo))).Hint);
    }

    [FatoBanco]
    public async Task F09_conteudo_travado_fora_do_rascunho_ate_reabrir()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        await Executar("UPDATE econ.laudos SET texto_final = 'TEXTO' WHERE id = @l", ("l", t.Laudo));
        await Executar("SELECT econ.laudo_mudar_situacao(@l, 'pronto')", ("l", t.Laudo));
        Assert.Equal("ECON-LAU-04", (await Falha("UPDATE econ.laudos SET impressao_diagnostica = 'Outra coisa.' WHERE id = @l", ("l", t.Laudo))).Hint);
        Assert.Equal("ECON-LAU-04", (await Falha("UPDATE econ.laudo_linhas SET texto_final = 'mudou' WHERE id = @x", ("x", t.LinhasFigado[0]))).Hint);
        Assert.Equal("ECON-LAU-04", (await Falha("INSERT INTO econ.laudo_linhas (laudo_id, laudo_estrutura_id, texto_final, ordem) VALUES (@l, @e, 'nova', 9)",
            ("l", t.Laudo), ("e", t.Figado))).Hint);
        Assert.Equal("ECON-LAU-04", (await Falha("UPDATE econ.laudo_estruturas SET titulo_impresso = 'X' WHERE id = @e", ("e", t.Baco))).Hint);
        // o que não é conteúdo continua livre (trava "em edição" entre computadores)
        await Executar("UPDATE econ.laudos SET em_edicao_por = NULL, em_edicao_desde = NULL WHERE id = @l", ("l", t.Laudo));
        // reabriu (com motivo, pela função): volta a editar
        await Executar("SELECT econ.laudo_mudar_situacao(@l, 'rascunho', 'Corrigir a ecotextura')", ("l", t.Laudo));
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

/// <summary>
/// V015 — ataques da auditoria hostil da V014, feitos com a conexão real do app (econcenter_app, sem DDL):
/// reabrir por SQL direto, usuário sem permissão, motivo, laudo inativo trocando de paciente e concorrência.
/// </summary>
public class Fase1AutorizacaoBancoTestes
{
    private static BancoEconcenter B => BancoTeste.Banco;
    private static Task<long> Longo(string sql, params (string, object?)[] p) => LaudoDeTeste.LongoAsync(B, sql, p);
    private static Task<object?> Executar(string sql, params (string, object?)[] p) => LaudoDeTeste.ExecutarAsync(B, sql, p);
    private static async Task<PostgresException> Falha(string sql, params (string, object?)[] p) =>
        await Assert.ThrowsAsync<PostgresException>(() => Executar(sql, p));

    internal const string SenhaDeTeste = "senha-de-teste-1";

    /// <summary>Entra de verdade (V017) com outro usuário, num "computador" próprio, e roda o SQL. <paramref name="fingirSer"/> põe outro id no GUC.</summary>
    internal static async Task<object?> ComoUsuario(string login, string sql, long? fingirSer = null, params (string, object?)[] p)
    {
        await using var b = new BancoEconcenter(BancoTeste.StringConexao, "PC-" + login);
        await BancoTeste.EntrarAsync(b, login, SenhaDeTeste);
        await using var con = await b.AbrirAsync();
        if (fingirSer is { } f)
            await using (var c = new NpgsqlCommand($"SELECT set_config('econ.usuario_id', '{f}', false)", con)) await c.ExecuteNonQueryAsync();
        await using var cmd = new NpgsqlCommand(sql, con);
        foreach (var (n, v) in p) cmd.Parameters.AddWithValue(n, v ?? DBNull.Value);
        return await cmd.ExecuteScalarAsync();
    }

    /// <summary>Cria (pela sessão do administrador dos testes) um usuário do perfil, com <see cref="SenhaDeTeste"/>. Devolve id e login.</summary>
    internal static async Task<(long Id, string Login)> UsuarioDoPerfilAsync(string perfil)
    {
        var login = "teste_" + Guid.NewGuid().ToString("N")[..10];
        // V022: usuário novo só por econ.criar_usuario (nasce com troca obrigatória)
        var id = await LaudoDeTeste.LongoAsync(BancoTeste.Banco, """
            SELECT econ.criar_usuario('Teste ' || @p, @l, @s, (SELECT id FROM econ.perfis WHERE nome ILIKE @p || '%' ORDER BY id LIMIT 1))
            """, ("p", perfil), ("l", login), ("s", Core.Seguranca.HashSenha.GerarParaBanco(SenhaDeTeste)));
        return (id, login);
    }

    [FatoBanco]
    public async Task Testes_rodam_como_o_usuario_real_do_app()
    {
        Assert.Equal("econcenter_app", (string?)await Executar("SELECT current_user"));
        Assert.False((bool)(await Executar("SELECT rolsuper FROM pg_roles WHERE rolname = current_user"))!);
    }

    [FatoBanco]
    public async Task App_nao_muda_situacao_por_SQL_direto()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        Assert.Equal("42501", (await Falha("UPDATE econ.laudos SET status = 'pronto' WHERE id = @l", ("l", t.Laudo))).SqlState);
        await Executar("SELECT econ.laudo_mudar_situacao(@l, 'pronto')", ("l", t.Laudo));
        // reabrir e editar na mesma transação por SQL direto: o primeiro passo já é recusado
        Assert.Equal("42501", (await Falha("UPDATE econ.laudos SET status = 'rascunho' WHERE id = @l; UPDATE econ.laudos SET texto_final = 'x' WHERE id = @l",
            ("l", t.Laudo))).SqlState);
        Assert.Equal("42501", (await Falha("UPDATE econ.laudos SET assinado_por = 0, assinado_em = now() WHERE id = @l", ("l", t.Laudo))).SqlState);
        // o registro das mudanças é só da função
        Assert.Equal("42501", (await Falha("INSERT INTO econ.laudo_transicoes (laudo_id, de, para) VALUES (@l, 'pronto', 'rascunho')", ("l", t.Laudo))).SqlState);
        Assert.Equal("42501", (await Falha("UPDATE econ.laudo_transicoes SET motivo = 'x' WHERE laudo_id = @l", ("l", t.Laudo))).SqlState);
    }

    [FatoBanco]
    public async Task Sem_permissao_nao_assina_nem_retifica_e_reabrir_exige_motivo()
    {
        var recepcao = await UsuarioDoPerfilAsync("Recep");
        var t = await LaudoDeTeste.NovoAsync(B);
        await Executar("SELECT econ.laudo_mudar_situacao(@l, 'pronto')", ("l", t.Laudo));
        var semAssinar = await Assert.ThrowsAsync<PostgresException>(() => ComoUsuario(recepcao.Login, "SELECT econ.laudo_mudar_situacao(@l, 'assinado')", null, ("l", t.Laudo)));
        Assert.Equal("ECON-LAU-06", semAssinar.Hint);
        await Executar("SELECT econ.laudo_mudar_situacao(@l, 'assinado')", ("l", t.Laudo));     // administrador assina

        var semRetificar = await Assert.ThrowsAsync<PostgresException>(() =>
            ComoUsuario(recepcao.Login, "SELECT econ.laudo_mudar_situacao(@l, 'rascunho', 'Quero mudar o texto')", null, ("l", t.Laudo)));
        Assert.Equal("ECON-LAU-06", semRetificar.Hint);
        // V017: a recepção se declarando o administrador no GUC continua sendo a recepção
        Assert.Equal("ECON-LAU-06", (await Assert.ThrowsAsync<PostgresException>(() =>
            ComoUsuario(recepcao.Login, "SELECT econ.laudo_mudar_situacao(@l, 'rascunho', 'Quero mudar o texto')", BancoTeste.UsuarioId, ("l", t.Laudo)))).Hint);

        Assert.Equal("ECON-LAU-07", (await Falha("SELECT econ.laudo_mudar_situacao(@l, 'rascunho')", ("l", t.Laudo))).Hint);
        await Executar("SELECT econ.laudo_mudar_situacao(@l, 'rascunho', 'Lado do cisto estava trocado')", ("l", t.Laudo));
        Assert.Equal(1L, await Longo("""
            SELECT count(*) FROM econ.laudo_transicoes
             WHERE laudo_id = @l AND de = 'assinado' AND para = 'rascunho' AND motivo = 'Lado do cisto estava trocado' AND usuario_id = @u
            """, ("l", t.Laudo), ("u", BancoTeste.UsuarioId)));
        Assert.Equal(3L, await Longo("SELECT count(*) FROM econ.laudo_transicoes WHERE laudo_id = @l", ("l", t.Laudo)));   // pronto, assinado, rascunho
    }

    [FatoBanco]
    public async Task Laudo_que_saiu_do_rascunho_nao_troca_de_paciente_mesmo_desativado()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        var outro = await Longo("INSERT INTO econ.pacientes (nome) VALUES ('Outro paciente') RETURNING id");
        var (at, pacienteOriginal) = ((long)(await Executar("SELECT atendimento_id FROM econ.laudos WHERE id = @l", ("l", t.Laudo)))!,
                                      (long)(await Executar("SELECT paciente_id FROM econ.laudos WHERE id = @l", ("l", t.Laudo)))!);
        await Executar("SELECT econ.laudo_mudar_situacao(@l, 'pronto')", ("l", t.Laudo));
        await Executar("UPDATE econ.laudos SET ativo = false WHERE id = @l", ("l", t.Laudo));   // pronto pode ser desativado
        Assert.Equal("ECON-LAU-03", (await Falha("UPDATE econ.atendimentos SET paciente_id = @p WHERE id = @a", ("p", outro), ("a", at))).Hint);
        Assert.Equal(pacienteOriginal, await Longo("SELECT paciente_id FROM econ.laudos WHERE id = @l", ("l", t.Laudo)));

        // assinado não é desativado
        var t2 = await LaudoDeTeste.NovoAsync(B);
        await Executar("SELECT econ.laudo_mudar_situacao(@l, 'pronto')", ("l", t2.Laudo));
        await Executar("SELECT econ.laudo_mudar_situacao(@l, 'assinado')", ("l", t2.Laudo));
        Assert.Equal("ECON-LAU-04", (await Falha("UPDATE econ.laudos SET ativo = false WHERE id = @l", ("l", t2.Laudo))).Hint);
    }

    [FatoBanco]
    public async Task Concorrencia_editar_enquanto_outro_marca_pronto()
    {
        // 1) quem marca pronto chega primeiro e ainda não confirmou: a inclusão espera e depois é recusada
        var t = await LaudoDeTeste.NovoAsync(B);
        await using var conPronto = await B.AbrirAsync();
        await using var txPronto = await conPronto.BeginTransactionAsync();
        await using (var c = new NpgsqlCommand("SELECT econ.laudo_mudar_situacao(@l, 'pronto')", conPronto, txPronto))
        {
            c.Parameters.AddWithValue("l", t.Laudo);
            await c.ExecuteScalarAsync();
        }
        await using var conIncluir = await B.AbrirAsync();
        var incluir = ExecutarEm(conIncluir, "INSERT INTO econ.laudo_linhas (laudo_id, laudo_estrutura_id, texto_final, ordem) VALUES (@l, @e, 'linha atrasada', 9)",
            ("l", t.Laudo), ("e", t.Figado));
        await EsperarBloqueioAsync(conIncluir.ProcessID, incluir);   // esperando a outra transação
        await txPronto.CommitAsync();
        var ex = await Assert.ThrowsAsync<PostgresException>(() => incluir);
        Assert.Equal("ECON-LAU-04", ex.Hint);

        // 2) a edição chega primeiro e ainda não confirmou: marcar pronto espera e entra depois, com a linha incluída
        var t2 = await LaudoDeTeste.NovoAsync(B);
        await using var conEdita = await B.AbrirAsync();
        await using var txEdita = await conEdita.BeginTransactionAsync();
        await using (var c = new NpgsqlCommand("INSERT INTO econ.laudo_linhas (laudo_id, laudo_estrutura_id, texto_final, ordem) VALUES (@l, @e, 'linha a tempo', 9)", conEdita, txEdita))
        {
            c.Parameters.AddWithValue("l", t2.Laudo);
            c.Parameters.AddWithValue("e", t2.Figado);
            await c.ExecuteNonQueryAsync();
        }
        await using var conMarca = await B.AbrirAsync();
        var pronto = ExecutarEm(conMarca, "SELECT econ.laudo_mudar_situacao(@l, 'pronto')", ("l", t2.Laudo));
        await EsperarBloqueioAsync(conMarca.ProcessID, pronto);
        await txEdita.CommitAsync();
        await pronto;
        Assert.Equal(1L, await Longo("SELECT count(*) FROM econ.laudo_linhas WHERE laudo_id = @l AND texto_final = 'linha a tempo'", ("l", t2.Laudo)));
    }

    private static async Task<object?> ExecutarEm(NpgsqlConnection con, string sql, params (string, object?)[] p)
    {
        await using var cmd = new NpgsqlCommand(sql, con);
        foreach (var (n, v) in p) cmd.Parameters.AddWithValue(n, v ?? DBNull.Value);
        return await cmd.ExecuteScalarAsync();
    }

    /// <summary>Barreira explícita: espera (até 10 s) o PostgreSQL mostrar a conexão parada num bloqueio; falha se terminar antes.</summary>
    private static async Task EsperarBloqueioAsync(int pid, Task operacao)
    {
        var limite = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < limite)
        {
            Assert.False(operacao.IsCompleted, "a operação terminou sem esperar a outra transação");
            if ((string?)await Executar("SELECT wait_event_type FROM pg_stat_activity WHERE pid = @p", ("p", pid)) == "Lock") return;
            await Task.Delay(25);
        }
        Assert.Fail("a conexão não ficou esperando o bloqueio em 10 s");
    }

    [FatoBanco]
    public async Task Retificar_nao_troca_paciente_nem_exame()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        var outro = await Longo("INSERT INTO econ.pacientes (nome) VALUES ('Outro paciente') RETURNING id");
        var at = (long)(await Executar("SELECT atendimento_id FROM econ.laudos WHERE id = @l", ("l", t.Laudo)))!;
        var ae = (long)(await Executar("SELECT atendimento_exame_id FROM econ.laudos WHERE id = @l", ("l", t.Laudo)))!;
        await Executar("SELECT econ.laudo_mudar_situacao(@l, 'pronto')", ("l", t.Laudo));
        await Executar("SELECT econ.laudo_mudar_situacao(@l, 'assinado')", ("l", t.Laudo));
        await Executar("SELECT econ.laudo_mudar_situacao(@l, 'rascunho', 'Retificar a conclusão')", ("l", t.Laudo));   // em rascunho de novo
        Assert.Equal("ECON-LAU-03", (await Falha("UPDATE econ.atendimentos SET paciente_id = @p WHERE id = @a", ("p", outro), ("a", at))).Hint);
        Assert.Equal("ECON-LAU-03", (await Falha("UPDATE econ.atendimento_exames SET exame_avulso_nome = 'Tireoide' WHERE id = @e", ("e", ae))).Hint);
        Assert.Equal("42501", (await Falha("UPDATE econ.laudos SET identidade_travada = false WHERE id = @l", ("l", t.Laudo))).SqlState);
        // o conteúdo, sim, pode ser corrigido na retificação
        await Executar("UPDATE econ.laudo_linhas SET texto_final = 'corrigido' WHERE id = @x", ("x", t.LinhasFigado[0]));

        // laudo que nunca saiu do rascunho: a recepção ainda corrige o paciente
        var novo = await LaudoDeTeste.NovoAsync(B);
        var atNovo = (long)(await Executar("SELECT atendimento_id FROM econ.laudos WHERE id = @l", ("l", novo.Laudo)))!;
        await Executar("UPDATE econ.atendimentos SET paciente_id = @p WHERE id = @a", ("p", outro), ("a", atNovo));
        Assert.Equal(outro, await Longo("SELECT paciente_id FROM econ.laudos WHERE id = @l", ("l", novo.Laudo)));
    }

    [FatoBanco]
    public async Task Papel_do_app_nao_vira_dono_nem_desliga_gatilhos()
    {
        Assert.Equal("f f f f f f", (string?)await Executar("""
            SELECT concat_ws(' ', rolsuper, rolcreaterole, rolcreatedb, rolreplication, rolbypassrls,
                             pg_has_role(current_user, 'econcenter_dono', 'MEMBER'))
              FROM pg_roles WHERE rolname = current_user
            """) is { } x ? x.Replace("false", "f").Replace("true", "t") : null);
        Assert.Equal("42501", (await Falha("SET ROLE econcenter_dono")).SqlState);
        Assert.Equal("42501", (await Falha("ALTER TABLE econ.laudos DISABLE TRIGGER tg_08_conteudo_travado")).SqlState);
        Assert.Equal("42501", (await Falha("UPDATE econ.laudos SET status = 'assinado' WHERE id = -1")).SqlState);
        // a função privilegiada não fica aberta a PUBLIC
        Assert.Equal(0L, await Longo("""
            SELECT count(*) FROM pg_proc p, aclexplode(coalesce(p.proacl, acldefault('f', p.proowner))) a
             WHERE p.oid = 'econ.laudo_mudar_situacao(bigint, text, text, integer)'::regprocedure AND a.grantee = 0
            """));
        Assert.Equal("econcenter_dono", (string?)await Executar(
            "SELECT pg_get_userbyid(proowner) FROM pg_proc WHERE oid = 'econ.laudo_mudar_situacao(bigint, text, text, integer)'::regprocedure"));
    }

    [FatoBanco]
    public async Task Dados_antigos_inconsistentes_ficam_listados()
    {
        Assert.Equal(0L, await Longo("SELECT count(*) FROM econ.integridade_pendencias WHERE resolvido_em IS NULL AND tabela = 'laudo_linhas'"));
        Assert.Equal("42501", (await Falha("INSERT INTO econ.integridade_pendencias (tabela, registro_id, regra) VALUES ('x', 1, 'y')")).SqlState);
    }
}

/// <summary>
/// V017 — identidade autenticada no banco (terceira auditoria hostil). Tudo com a conexão real do app (econcenter_app):
/// o GUC econ.usuario_id não vale nada, a senha é conferida pelo banco, tentativas e bloqueio ficam no banco.
/// </summary>
public class Fase1IdentidadeAutenticadaTestes
{
    private static BancoEconcenter B => BancoTeste.Banco;

    private static async Task<object?> SemSessao(string sql, params (string, object?)[] p)
    {
        await using var b = new BancoEconcenter(BancoTeste.StringConexao, "PC-SEM-LOGIN");
        await using var con = await b.AbrirAsync();
        await using var cmd = new NpgsqlCommand(sql, con);
        foreach (var (n, v) in p) cmd.Parameters.AddWithValue(n, v ?? DBNull.Value);
        return await cmd.ExecuteScalarAsync();
    }

    private static async Task<string> TentarEntrarAsync(string login, string senha)
    {
        await using var b = new BancoEconcenter(BancoTeste.StringConexao, "PC-LOGIN");
        try { await BancoTeste.EntrarAsync(b, login, senha); return "ok"; }
        catch (InvalidOperationException ex) { return ex.Message.Contains("bloqueado") ? "bloqueado" : "invalido"; }
    }

    [FatoBanco]
    public async Task Sem_login_o_GUC_nao_da_identidade_nenhuma()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        await LaudoDeTeste.ExecutarAsync(B, "SELECT econ.laudo_mudar_situacao(@l, 'pronto')", ("l", t.Laudo));
        Assert.IsType<DBNull>(await SemSessao("SELECT econ.usuario_atual() FROM (SELECT set_config('econ.usuario_id', @u, false)) x",
            ("u", BancoTeste.UsuarioId.ToString())));
        var ex = await Assert.ThrowsAsync<PostgresException>(() => SemSessao(
            "SELECT econ.laudo_mudar_situacao(@l, 'rascunho', 'Tentativa sem login') FROM (SELECT set_config('econ.usuario_id', @u, false)) x",
            ("u", BancoTeste.UsuarioId.ToString()), ("l", t.Laudo)));
        Assert.Equal("ECON-LAU-06", ex.Hint);
        Assert.Equal(BancoTeste.UsuarioId, await LaudoDeTeste.LongoAsync(B, "SELECT econ.usuario_atual()"));
    }

    [FatoBanco]
    public async Task Senha_errada_bloqueia_no_banco_e_hash_lido_nao_serve_de_senha()
    {
        var (_, login) = await Fase1AutorizacaoBancoTestes.UsuarioDoPerfilAsync("Recep");
        Assert.Equal("ok", await TentarEntrarAsync(login, Fase1AutorizacaoBancoTestes.SenhaDeTeste));
        // V019: o app nem lê o resumo da senha (e, se lesse, o SHA-256 da chave não serve de chave)
        Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() =>
            LaudoDeTeste.ExecutarAsync(B, "SELECT senha_hash FROM econ.usuarios WHERE login = @l", ("l", login)))).SqlState);
        Assert.Equal("invalido", await Fase1ComputadorTestes.EntrarCruAsync(login, new byte[32]));   // V020: resposta inventada
        for (var i = 0; i < 3; i++) Assert.Equal("invalido", await TentarEntrarAsync(login, "errada" + i));   // 1 + 3 erros
        Assert.Equal("bloqueado", await TentarEntrarAsync(login, "errada-final"));                         // 5º erro bloqueia
        Assert.Equal("bloqueado", await TentarEntrarAsync(login, Fase1AutorizacaoBancoTestes.SenhaDeTeste)); // nem a certa entra
        // o app não zera o contador nem tira o bloqueio de ninguém sem cfg_users
        var (_, outro) = await Fase1AutorizacaoBancoTestes.UsuarioDoPerfilAsync("Recep");
        var ex = await Assert.ThrowsAsync<PostgresException>(() => Fase1AutorizacaoBancoTestes.ComoUsuario(outro,
            "UPDATE econ.usuarios SET tentativas_falhas = 0, bloqueado_ate = NULL WHERE login = @l", null, ("l", login)));
        Assert.Equal("42501", ex.SqlState);   // V021: nem tem permissão nessas colunas (desbloqueio só por econ.redefinir_senha)
    }

    [FatoBanco]
    public async Task Recepcao_nao_se_promove_nem_troca_senha_de_outro_mas_troca_a_propria()
    {
        var (id, login) = await Fase1AutorizacaoBancoTestes.UsuarioDoPerfilAsync("Recep");
        Assert.Equal("ECON-AUT-02", (await Assert.ThrowsAsync<PostgresException>(() =>
            Fase1AutorizacaoBancoTestes.ComoUsuario(login, "UPDATE econ.usuarios SET perfil_id = 0 WHERE id = @i", null, ("i", id)))).Hint);
        Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() =>
            Fase1AutorizacaoBancoTestes.ComoUsuario(login, "UPDATE econ.usuarios SET senha_hash = 'x' WHERE id = @i", null, ("i", BancoTeste.UsuarioId)))).SqlState);
        Assert.Equal("ECON-AUT-02", (await Assert.ThrowsAsync<PostgresException>(() =>
            Fase1AutorizacaoBancoTestes.ComoUsuario(login, "UPDATE econ.perfil_permissoes SET permitido = true WHERE perfil_id = (SELECT perfil_id FROM econ.usuarios WHERE id = @i)", null, ("i", id)))).Hint);
        Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() =>   // V022: nem INSERT o app tem mais
            Fase1AutorizacaoBancoTestes.ComoUsuario(login, "INSERT INTO econ.usuarios (nome, login, senha_hash, perfil_id) VALUES ('Intruso', 'intruso' || random(), 'x', 0)"))).SqlState);
        // a própria senha, sim (V021: só pela função, que usa quem está na sessão)
        await Fase1AutorizacaoBancoTestes.ComoUsuario(login, "SELECT econ.trocar_minha_senha(@s)", null,
            ("s", Core.Seguranca.HashSenha.GerarParaBanco(Fase1AutorizacaoBancoTestes.SenhaDeTeste)));
    }

    [FatoBanco]
    public async Task Sessao_e_registros_de_login_so_pelas_funcoes_e_sair_encerra()
    {
        Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => LaudoDeTeste.ExecutarAsync(B,
            "INSERT INTO econ.sessoes (usuario_id, estacao_id) SELECT @u, min(id) FROM econ.estacoes", ("u", BancoTeste.UsuarioId)))).SqlState);
        Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => LaudoDeTeste.ExecutarAsync(B,
            "UPDATE econ.conexoes_autenticadas SET sessao_id = sessao_id"))).SqlState);
        Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => LaudoDeTeste.ExecutarAsync(B,
            "INSERT INTO econ.tentativas_login (login, sucesso) VALUES ('x', true)"))).SqlState);
        Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => LaudoDeTeste.ExecutarAsync(B,
            "UPDATE econ.sessoes SET encerrada_em = NULL"))).SqlState);

        // sair: a sessão acaba e o mesmo código não religa
        await using var b = new BancoEconcenter(BancoTeste.StringConexao, "PC-SAIR");
        await BancoTeste.EntrarAsync(b, BancoTeste.Login, Environment.GetEnvironmentVariable("ECON_TESTE_SENHA") ?? "testes-econcenter-local");
        await using (var con = await b.AbrirAsync())
        await using (var c = new NpgsqlCommand("SELECT econ.sair()", con)) await c.ExecuteNonQueryAsync();
        var erro = await Assert.ThrowsAsync<RegraNegocioException>(() => b.AbrirAsync());
        Assert.Contains("sessão foi encerrada", erro.Message);
    }
}

/// <summary>
/// V018 — ataques da quarta auditoria hostil, com a conexão real do app e sessões de verdade:
/// ligar a conexão à sessão de outra pessoa, usar o celular de outra pessoa, funções privilegiadas fora da lista,
/// conexão reaproveitada pelo pool, sessão sem sinal e descoberta de logins.
/// </summary>
public class Fase1SessaoSemAtalhoTestes
{
    private static BancoEconcenter B => BancoTeste.Banco;

    private static async Task<object?> Em(BancoEconcenter b, string sql, params (string, object?)[] p)
    {
        await using var con = await b.AbrirAsync();
        await using var cmd = new NpgsqlCommand(sql, con);
        foreach (var (n, v) in p) cmd.Parameters.AddWithValue(n, v ?? DBNull.Value);
        return await cmd.ExecuteScalarAsync();
    }

    private static async Task<(BancoEconcenter Banco, long Id)> RecepcaoNoPcAsync()
    {
        var (id, login) = await Fase1AutorizacaoBancoTestes.UsuarioDoPerfilAsync("Recep");
        var b = new BancoEconcenter(BancoTeste.StringConexao, "PC-RECEPCAO");
        await BancoTeste.EntrarAsync(b, login, Fase1AutorizacaoBancoTestes.SenhaDeTeste);
        return (b, id);
    }

    [FatoBanco]
    public async Task Ataque1_ligar_a_conexao_na_sessao_do_administrador_e_recusado()
    {
        var (rec, recId) = await RecepcaoNoPcAsync();
        await using var _ = rec;
        var sessaoAdmin = await LaudoDeTeste.LongoAsync(B, "SELECT sessao_id FROM econ.conexoes_autenticadas WHERE pid = pg_backend_pid()");
        await using var con = await rec.AbrirAsync();
        await using (var c = new NpgsqlCommand("SELECT econ.vincular_conexao(@s, NULL)", con))
        {
            c.Parameters.AddWithValue("s", sessaoAdmin);
            Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteNonQueryAsync())).SqlState);
        }
        await using (var c = new NpgsqlCommand("SELECT econ.usuario_atual()", con))
            Assert.Equal(recId, (long)(await c.ExecuteScalarAsync())!);   // continua sendo a recepção
    }

    [FatoBanco]
    public async Task Funcoes_privilegiadas_do_app_sao_so_as_da_lista()
    {
        var expostas = new List<string>();
        await using (var con = await B.AbrirAsync())
        await using (var c = new NpgsqlCommand("""
            SELECT p.oid::regprocedure::text FROM pg_proc p
             WHERE p.pronamespace = 'econ'::regnamespace AND p.prosecdef AND has_function_privilege(current_user, p.oid, 'EXECUTE')
             ORDER BY 1
            """, con))
        await using (var r = await c.ExecuteReaderAsync())
            while (await r.ReadAsync()) expostas.Add(r.GetString(0).Replace("econ.", ""));
        Assert.Equal(["celular_autorizar(bigint,text,text)", "celular_desativar(bigint,integer)", "celular_registrar_acesso(bigint)",
                      "credencial_copia()", "criar_usuario(text,text,text,bigint)", "desafio()",
                      "entrar(text,bytea,text,text,bigint,bytea,bytea)", "laudo_mudar_situacao(bigint,text,text,integer)",
                      "login_parametros(text)", "provar_sessao(text,bigint,bytea)", "redefinir_senha(bigint,text,integer)",
                      "revogar_dispositivo(bigint)", "sair()", "sinal()", "trocar_minha_senha(text,bytea)", "usar_sessao(text,bigint)",
                      "usuario_atual()"], expostas.Order(StringComparer.Ordinal));
    }

    [FatoBanco]
    public async Task Ataque3_celular_de_outra_pessoa_nao_vale_com_a_minha_sessao()
    {
        var (rec, _) = await RecepcaoNoPcAsync();
        await using var __ = rec;
        var (cel, _) = await Econcenter.Dados.Celular.CelularesRepositorio.AutorizarAsync(B, BancoTeste.UsuarioId, "Celular do administrador", "https://teste.local");
        // com o código de sessão VERDADEIRO da recepção, pedir o celular do administrador: o banco recusa a ligação
        var comoCelular = rec.ComoEstacao("Celular roubado");
        await using (comoCelular)
        {
            comoCelular.DefinirCelular(cel.Id);
            await Assert.ThrowsAsync<RegraNegocioException>(() => comoCelular.AbrirAsync());
        }
        // a ponte, com a recepção no PC, responde que o celular não é dela
        await using var ponte = new Econcenter.Dados.Celular.PonteCelularLaco(rec);
        var ativo = (await Econcenter.Dados.Celular.CelularesRepositorio.AtivosAsync(B)).Single(x => x.Id == cel.Id);
        var resp = await ponte.AtenderAsync(ativo, new System.Text.Json.Nodes.JsonObject { ["id"] = "x1", ["t"] = "fila" }, default);
        Assert.False(resp["ok"]!.GetValue<bool>());
        Assert.Contains("dono dele", resp["erro"]!.GetValue<string>());
    }

    [FatoBanco]
    public async Task Conexao_reaproveitada_pelo_pool_nao_herda_a_sessao()
    {
        await using var pc = new BancoEconcenter(BancoTeste.StringConexao, "PC-POOL");
        var (_, login) = await Fase1AutorizacaoBancoTestes.UsuarioDoPerfilAsync("Recep");
        var id = await BancoTeste.EntrarAsync(pc, login, Fase1AutorizacaoBancoTestes.SenhaDeTeste);
        int pid;
        await using (var con = await pc.AbrirAsync())
        {
            pid = con.ProcessID;
            await using var c = new NpgsqlCommand("SELECT econ.usuario_atual()", con);
            Assert.Equal(id, (long)(await c.ExecuteScalarAsync())!);
        }
        pc.DefinirSessao(null);   // saiu (ou trocou de pessoa): a mesma conexão física volta do pool sem ninguém
        await using (var con = await pc.AbrirAsync())
        {
            Assert.Equal(pid, con.ProcessID);
            await using var c = new NpgsqlCommand("SELECT econ.usuario_atual()", con);
            Assert.IsType<DBNull>(await c.ExecuteScalarAsync());
        }
    }

    [FatoBanco]
    public async Task Sinal_renova_so_a_propria_sessao_e_app_nao_mexe_em_sessoes()
    {
        Assert.True((bool)(await Em(B, "SELECT econ.sinal()"))!);
        Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => Em(B, "UPDATE econ.sessoes SET ultimo_sinal_em = now()"))).SqlState);
        Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => Em(B, "SELECT valor FROM econ.segredo_servidor"))).SqlState);
        // a regra de validade: 15 minutos sem sinal = sessão morta
        Assert.False((bool)(await Em(B, "SELECT econ.sessao_viva(NULL, now() - interval '1 hour', now() - interval '16 minutes')"))!);
        Assert.True((bool)(await Em(B, "SELECT econ.sessao_viva(NULL, now() - interval '9 hours', now() - interval '1 minute')"))!);
        Assert.False((bool)(await Em(B, "SELECT econ.sessao_viva(now(), now(), now())"))!);
    }

    [FatoBanco]
    public async Task Login_inexistente_nao_se_revela_pelo_salt()
    {
        var a = (string)(await Em(B, "SELECT salt FROM econ.login_parametros('ninguem_aqui_123')"))!;
        Assert.Equal(a, (string)(await Em(B, "SELECT salt FROM econ.login_parametros('NINGUEM_AQUI_123')"))!);   // estável
        var formulaAntiga = Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes("econcenter:ninguem_aqui_123"))[..16]);
        Assert.NotEqual(formulaAntiga, a);
    }
}

/// <summary>
/// V019 — quinta auditoria: código de sessão capturado não serve em outra máquina; o app não lê senha_hash nem token_hash;
/// o sinal real do app (EstacoesRepositorio.SinalAsync, chamado a cada minuto pela Sessao do desktop) renova a sessão.
/// </summary>
public class Fase1SessaoPresaAMaquinaTestes
{
    private static BancoEconcenter B => BancoTeste.Banco;

    // V022: o certificado do servidor só tem nomes; para simular outro endereço de origem (IP ou socket) a conferência
    // do nome é afrouxada SÓ neste teste (VerifyCA ainda confere a autoridade da clínica); socket local não tem TLS.
    private static string ComHost(string host) => new NpgsqlConnectionStringBuilder(BancoTeste.StringConexao)
    {
        Host = host,
        SslMode = host.StartsWith('/') ? SslMode.Disable : SslMode.VerifyCA,
    }.ConnectionString;

    /// <summary>
    /// Um caminho até o mesmo banco que chegue com OUTRO endereço de origem (simula outro computador):
    /// IPv6 local, IP da rede desta máquina, ou o socket local indicado em ECON_TESTE_SOCKET.
    /// </summary>
    private static async Task<string?> OutroEnderecoAsync()
    {
        var candidatos = new List<string> { "::1" };
        try
        {
            candidatos.AddRange(System.Net.Dns.GetHostAddresses(System.Net.Dns.GetHostName())
                .Where(e => !System.Net.IPAddress.IsLoopback(e)).Select(e => e.ToString()));
        }
        catch (System.Net.Sockets.SocketException) { }
        if (Environment.GetEnvironmentVariable("ECON_TESTE_SOCKET") is { Length: > 0 } sock) candidatos.Add(sock);
        foreach (var host in candidatos)
        {
            var cs = new NpgsqlConnectionStringBuilder(ComHost(host)) { Timeout = 3, Pooling = false }.ConnectionString;
            try
            {
                await using var con = new NpgsqlConnection(cs);
                await con.OpenAsync();
                await using var c = new NpgsqlCommand("SELECT coalesce(host(inet_client_addr()), 'socket')", con);
                if ((string?)await c.ExecuteScalarAsync() is { } origem && origem != "127.0.0.1")
                    return new NpgsqlConnectionStringBuilder(cs) { Pooling = true }.ConnectionString;
            }
            catch (Exception ex) when (ex is NpgsqlException or System.Net.Sockets.SocketException or OverflowException or TimeoutException) { }
        }
        return null;
    }

    [FatoBanco]
    public async Task Codigo_capturado_nao_serve_em_outra_maquina()
    {
        var (_, login) = await Fase1AutorizacaoBancoTestes.UsuarioDoPerfilAsync("Recep");
        // "máquina 1" chega pelo endereço IPv4 da própria máquina; "máquina 2" pelo IPv6 — dois endereços de origem diferentes
        await using var maquina1 = new BancoEconcenter(ComHost("127.0.0.1"), "PC-1");
        var (id, codigo) = await BancoTeste.EntrarComCodigoAsync(maquina1, login, Fase1AutorizacaoBancoTestes.SenhaDeTeste);
        await using (var con = await maquina1.AbrirAsync())
        await using (var c = new NpgsqlCommand("SELECT econ.usuario_atual()", con))
            Assert.Equal(id, (long)(await c.ExecuteScalarAsync())!);

        var outra = await OutroEnderecoAsync()
                    ?? throw new Xunit.Sdk.XunitException("Nenhum outro caminho até o banco de testes (IPv6 local, IP da rede ou socket em ECON_TESTE_SOCKET).");
        await using var maquina2 = new BancoEconcenter(outra, "PC-2");
        maquina2.DefinirSessao(codigo);   // o código roubado, apresentado de outro endereço
        await Assert.ThrowsAsync<RegraNegocioException>(() => maquina2.AbrirAsync());

        // na máquina do login, duas conexões ao mesmo tempo continuam funcionando (o app abre várias)
        await using var a = await maquina1.AbrirAsync();
        await using var b = await maquina1.AbrirAsync();
        Assert.NotEqual(a.ProcessID, b.ProcessID);
    }

    [FatoBanco]
    public async Task App_nao_le_resumo_de_senha_nem_de_codigo_mas_le_o_resto()
    {
        await using var con = await B.AbrirAsync();
        foreach (var sql in new[] { "SELECT senha_hash FROM econ.usuarios LIMIT 1", "SELECT token_hash FROM econ.sessoes LIMIT 1",
                                    "SELECT * FROM econ.usuarios LIMIT 1" })
        {
            await using var c = new NpgsqlCommand(sql, con);
            Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteScalarAsync())).SqlState);
        }
        await using var ok = new NpgsqlCommand("SELECT count(nome) + count(login) FROM econ.usuarios", con);
        Assert.True((long)(await ok.ExecuteScalarAsync())! > 0);
    }

    [FatoBanco]
    public async Task Sinal_real_do_app_renova_a_sessao_de_quem_esta_no_pc()
    {
        await using var pc = BancoTeste.OutroComputador("PC-SINAL");
        long sessao;
        DateTime? antes;
        await using (var con = await pc.AbrirAsync())
        {
            await using var c = new NpgsqlCommand("""
                SELECT s.id, s.ultimo_sinal_em FROM econ.sessoes s JOIN econ.conexoes_autenticadas x ON x.sessao_id = s.id
                 WHERE x.pid = pg_backend_pid()
                """, con);
            await using var r = await c.ExecuteReaderAsync();
            await r.ReadAsync();
            (sessao, antes) = (r.GetInt64(0), r.IsDBNull(1) ? null : r.GetDateTime(1));
        }
        await EstacoesRepositorio.SinalAsync(pc, sessao);   // o mesmo método que o Timer da Sessao chama a cada minuto
        var depois = (DateTime)(await LaudoDeTeste.ExecutarAsync(B, "SELECT ultimo_sinal_em FROM econ.sessoes WHERE id = @s", ("s", sessao)))!;
        Assert.True(antes is null || depois > antes);
    }
}
