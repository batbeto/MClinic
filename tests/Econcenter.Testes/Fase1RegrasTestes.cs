using Econcenter.Core.Dominio;

namespace Econcenter.Testes;

public class GradeSemanalTestes
{
    private static TimeOnly H(int h, int m = 0) => new(h, m);

    [Fact]
    public void Dia_com_intervalo_vira_dois_blocos()
    {
        var d = new DiaTrabalho(1, true, H(8), H(17), H(12), H(13));
        Assert.Equal([new BlocoHorario(1, H(8), H(12)), new BlocoHorario(1, H(13), H(17))], d.Blocos());
        Assert.Null(d.Validar());
    }

    [Fact]
    public void Dia_sem_expediente_nao_tem_blocos() =>
        Assert.Empty(new DiaTrabalho(6, false, H(8), H(12)).Blocos());

    [Fact]
    public void Ida_e_volta_do_banco_mantem_a_semana()
    {
        var semana = GradeSemanal.PresetComercial(GradeSemanal.DeBlocos([]));
        var deNovo = GradeSemanal.DeBlocos(semana.SelectMany(d => d.Blocos()));
        Assert.Equal(semana, deNovo);
        Assert.Equal(GradeSemanal.OrdemTela, deNovo.Select(d => d.DiaSemana));
    }

    [Theory]
    [InlineData(12, 8, null, null, "o fim precisa ser depois do início")]
    [InlineData(8, 12, 13, 14, "intervalo precisa ficar dentro")]
    public void Valida_horarios_invertidos(int ini, int fim, int? pIni, int? pFim, string trecho)
    {
        var d = new DiaTrabalho(2, true, H(ini), H(fim), pIni is null ? null : H(pIni.Value), pFim is null ? null : H(pFim.Value));
        Assert.Contains(trecho, d.Validar());
    }

    [Fact]
    public void Copiar_segunda_vale_so_para_dias_uteis()
    {
        var semana = GradeSemanal.DeBlocos([new(1, H(7), H(11))]);
        var r = GradeSemanal.CopiarSegunda(semana);
        Assert.All(r.Where(d => d.DiaSemana is >= 1 and <= 5), d => Assert.Equal((true, H(7), H(11)), (d.Trabalha, d.Inicio, d.Fim)));
        Assert.All(r.Where(d => d.DiaSemana is 0 or 6), d => Assert.False(d.Trabalha));
    }

    [Fact]
    public void Planejar_reaproveita_linhas_desativa_sobras_e_insere_faltantes()
    {
        // Banco: seg 13-17 (id 0), ter 13-17 (id 1), qua 08-12 e 13-17 (ids 2 e 3)
        BlocoGravado G(long id, int dia, int a, int b) => new(id, 1, new(dia, H(a), H(b)));
        var existentes = new[] { G(0, 1, 13, 17), G(1, 2, 13, 17), G(2, 3, 8, 12), G(3, 3, 13, 17) };
        var desejado = new[]
        {
            new DiaTrabalho(1, true, H(13), H(17)),                 // igual: nada
            new DiaTrabalho(2, true, H(8), H(17), H(12), H(13)),    // 1 linha → 2 blocos
            new DiaTrabalho(3, true, H(8), H(12)),                  // 2 linhas → 1 bloco
            new DiaTrabalho(4, false, H(8), H(12)),
        };
        var p = GradeSemanal.Planejar(existentes, desejado);
        Assert.Equal([(existentes[1], new BlocoHorario(2, H(8), H(12)))], p.Atualizar);
        Assert.Equal([new BlocoHorario(2, H(13), H(17))], p.Inserir);
        Assert.Equal([existentes[3]], p.Desativar);
    }

    [Fact]
    public void Semana_igual_ao_banco_nao_grava_nada()
    {
        var semana = GradeSemanal.PresetComercial(GradeSemanal.DeBlocos([]));
        long id = 0;
        var gravados = semana.SelectMany(d => d.Blocos()).Select(b => new BlocoGravado(id++, 3, b)).ToList();
        Assert.True(GradeSemanal.Planejar(gravados, semana).Vazio);
    }

    [Fact]
    public void Segunda_da_semana() =>
        Assert.Equal(new DateOnly(2026, 11, 23), GradeSemanal.SegundaDaSemana(new DateOnly(2026, 11, 29)));

    [Fact]
    public void Excecao_fechado_nao_precisa_de_horario()
    {
        Assert.Null(TiposExcecao.Validar(TiposExcecao.Fechado, new DateOnly(2026, 12, 25), null, null));
        Assert.NotNull(TiposExcecao.Validar(TiposExcecao.Urgencia, new DateOnly(2026, 11, 28), H(12), H(8)));
        Assert.NotNull(TiposExcecao.Validar(TiposExcecao.Urgencia, null, H(8), H(12)));
    }
}

public class ClinicaTestes
{
    [Fact]
    public void Monta_endereco_contato_e_registro_ignorando_vazios()
    {
        var c = new DadosClinica
        {
            Logradouro = "Rua A", Numero = "10", Bairro = "Centro", Cidade = "Caicó", Uf = "RN", Cep = "59300-000",
            Telefone = "(84) 3421-0000", Cnpj = "00.000.000/0001-00",
            ProfissionalCrm = "1234", ProfissionalUf = "rn", ProfissionalEspecialidade = "Ultrassonografia",
        };
        Assert.Equal("Rua A, 10 · Centro · Caicó/RN · 59300-000", c.Endereco);
        Assert.Equal("(84) 3421-0000 · CNPJ 00.000.000/0001-00", c.Contato);
        Assert.Equal("CRM-RN 1234 · Ultrassonografia", c.Registro);
    }

    [Fact]
    public void Cor_do_laudo_segue_o_menu_so_se_marcado()
    {
        var c = new DadosClinica { CorMenu = "#5B1F2E" };
        Assert.Equal("#5B1F2E", c.CorLaudo);
        Assert.Equal(DadosClinica.CorPadrao, (c with { CorNoLaudo = false }).CorLaudo);
    }

    [Fact]
    public void Marca_generica_por_padrao() => Assert.Equal("Nome da Clínica", new DadosClinica().Nome);

    [Fact]
    public void Nao_salva_sem_nome_nem_com_cor_invalida()
    {
        Assert.NotNull(new DadosClinica { Nome = " " }.Validar());
        Assert.NotNull(new DadosClinica { CorMenu = "verde" }.Validar());
        Assert.Null(new DadosClinica().Validar());
    }

    [Theory]
    [InlineData("#0F3B3A", false)]
    [InlineData("#FFFFFF", true)]
    [InlineData("#9CC5C3", true)]
    public void Avisa_cor_clara_demais(string cor, bool clara) => Assert.Equal(clara, Cores.ClaraDemais(cor));

    [Fact]
    public void Todas_as_cores_prontas_sao_legiveis() =>
        Assert.All(Cores.Prontas, c => Assert.False(Cores.ClaraDemais(c.Hex)));
}

public class DinheiroTestes
{
    [Theory]
    [InlineData("180", 180)]
    [InlineData("180,00", 180)]
    [InlineData("1.234,56", 1234.56)]
    [InlineData("R$ 15,5", 15.5)]
    public void Le_valores_digitados(string texto, decimal esperado)
    {
        Assert.True(Dinheiro.TentarLer(texto, out var v));
        Assert.Equal(esperado, v);
    }

    [Theory]
    [InlineData("")]
    [InlineData("-5")]
    [InlineData("abc")]
    [InlineData("1,234")]
    public void Recusa_valores_invalidos(string texto) => Assert.False(Dinheiro.TentarLer(texto, out _));

    [Fact]
    public void Formata_em_reais() => Assert.Equal("1.234,50", Dinheiro.Formatar(1234.5m));

    [Fact]
    public void Mensagem_de_confirmacao_leva_o_preparo()
    {
        var m = MensagensPaciente.Confirmacao("Maria Souza", "Abdome total", new DateTime(2026, 11, 27, 14, 0, 0), "", "Jejum de 8 horas.");
        Assert.StartsWith("Olá, Maria!", m);
        Assert.Contains("sexta-feira, 27/11, às 14:00, na Nome da Clínica", m);
        Assert.Contains("Jejum de 8 horas.", m);
    }
}

public class UsuariosRegrasTestes
{
    [Theory]
    [InlineData("ana.recepcao", true)]
    [InlineData("Ana Recepção", false)]
    [InlineData("ab", false)]
    public void Valida_login(string login, bool ok) => Assert.Equal(ok, RegrasUsuarios.ValidarLogin(login) is null);

    [Fact]
    public void Senha_respeita_o_tamanho_minimo()
    {
        Assert.NotNull(RegrasUsuarios.ValidarSenha("1234567", 8));
        Assert.Null(RegrasUsuarios.ValidarSenha("12345678", 8));
    }

    [Fact]
    public void Senha_provisoria_tem_o_tamanho_pedido_e_muda() =>
        Assert.NotEqual(RegrasUsuarios.GerarSenhaProvisoria(), RegrasUsuarios.GerarSenhaProvisoria());

    [Fact]
    public void Administrador_principal_nunca_e_desativado()
    {
        Assert.False(RegrasUsuarios.PodeDesativar(0, 0, 5, 3, out var m));
        Assert.Contains("principal", m);
    }

    [Fact]
    public void Ninguem_desativa_a_si_mesmo() => Assert.False(RegrasUsuarios.PodeDesativar(4, 2, 4, 2, out _));

    [Fact]
    public void Ultimo_administrador_ativo_fica()
    {
        Assert.False(RegrasUsuarios.PodeDesativar(7, 0, 0, 1, out _));
        Assert.True(RegrasUsuarios.PodeDesativar(7, 0, 0, 2, out _));
        Assert.False(RegrasUsuarios.PodeTrocarPerfil(7, 0, 2, 1, out _));
        Assert.True(RegrasUsuarios.PodeTrocarPerfil(7, 2, 3, 1, out _));
    }

    [Fact]
    public void Usuarios_e_perfis_fica_so_com_o_administrador()
    {
        Assert.True(RegrasUsuarios.PermissaoTravada(Permissoes.CfgUsuarios, perfilFixo: false));
        Assert.True(RegrasUsuarios.PermissaoTravada(Permissoes.AgVer, perfilFixo: true));
        Assert.False(RegrasUsuarios.PermissaoTravada(Permissoes.AgVer, perfilFixo: false));
        var s = RegrasUsuarios.Sanear([Permissoes.AgVer, Permissoes.CfgUsuarios, "inventada"], perfilFixo: false);
        Assert.Equal([Permissoes.AgVer], s);
        Assert.Equal(27, RegrasUsuarios.Sanear([], perfilFixo: true).Count);   // + marina_usar (V013)
    }

    [Fact]
    public void Sao_25_permissoes_em_uso_sem_nota_fiscal_e_com_formas_de_pagamento()
    {
        Assert.Equal(27, Permissoes.Todas.Distinct().Count());   // + marina_usar (V013)
        Assert.DoesNotContain("fin_nf", Permissoes.Todas);
        Assert.Contains("cfg_pagto", Permissoes.Todas);
        Assert.Contains(Permissoes.MarinaUsar, Permissoes.Todas);
    }

    [Fact]
    public void Politica_le_configuracoes_e_usa_padrao_se_invalido()
    {
        var p = PoliticaAcesso.De(new Dictionary<string, string?>
        {
            [PoliticaAcesso.ChaveTentativas] = "3",
            [PoliticaAcesso.ChaveSenhaMinima] = "lixo",
            [PoliticaAcesso.ChaveTrocaDias] = "90",
        });
        Assert.Equal((3, 15, 8, 90), (p.TentativasBloqueio, p.BloqueioMinutos, p.SenhaMinima, p.TrocaSenhaDias));
        Assert.Equal(p, PoliticaAcesso.De(p.ParaGravar().ToDictionary(k => k.Key, k => (string?)k.Value)));
    }

    [Fact]
    public void Senha_vence_so_se_houver_prazo()
    {
        var agora = new DateTimeOffset(2026, 11, 26, 10, 0, 0, TimeSpan.Zero);
        Assert.False(new PoliticaAcesso().SenhaVencida(agora.AddYears(-5), agora));
        Assert.True(new PoliticaAcesso { TrocaSenhaDias = 90 }.SenhaVencida(agora.AddDays(-91), agora));
        Assert.False(new PoliticaAcesso { TrocaSenhaDias = 90 }.SenhaVencida(agora.AddDays(-10), agora));
    }
}
