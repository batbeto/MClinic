using Econcenter.Core.Dominio;
using Econcenter.Dados;
using Econcenter.Dados.Repositorios;
using Npgsql;

namespace Econcenter.Testes;

/// <summary>Regras da Fase 1 conferidas no PostgreSQL de verdade (banco econcenter_teste, usuário econcenter_app).</summary>
[Collection("banco")]
public class Fase1BancoTestes
{
    private static BancoEconcenter B => BancoTeste.Banco;
    private static string Unico(string prefixo) => $"{prefixo} {Guid.NewGuid():N}"[..(prefixo.Length + 9)];

    [FatoBanco]
    public async Task Ids_comecam_em_zero_e_administrador_e_o_perfil_0()
    {
        var perfis = await PerfisRepositorio.ListarAsync(B, incluirDesativados: true);
        var adm = perfis.Single(p => p.Id == 0);
        Assert.Equal(("PRF-000000", "Administrador", true), (adm.Codigo, adm.Nome, adm.Fixo));
    }

    [FatoBanco]
    public async Task App_nao_consegue_apagar_nada()
    {
        await using var con = await B.AbrirAsync();
        await using var c = new NpgsqlCommand("DELETE FROM econ.exames WHERE id = -1", con);
        var ex = await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
    }

    [FatoBanco]
    public async Task Clinica_salva_e_trava_edicao_concorrente()
    {
        var (d, logo) = await ClinicaRepositorio.ObterAsync(B);
        var versaoLida = d.VersaoLinha;
        d.Slogan = Unico("Slogan");
        d.ProfissionalCrm = "1234";
        d.ProfissionalUf = "RN";
        var nova = await ClinicaRepositorio.SalvarAsync(B, d, trocarLogo: false, logo: null);
        Assert.Equal(versaoLida + 1, nova);

        var (relida, logoRelida) = await ClinicaRepositorio.ObterAsync(B);
        Assert.Equal(d.Slogan, relida.Slogan);
        Assert.Equal(logo?.Bytes, logoRelida?.Bytes);   // logo intacta

        // Outro computador ainda com a versão antiga
        d.VersaoLinha = versaoLida;
        await Assert.ThrowsAsync<ConflitoEdicaoException>(() => ClinicaRepositorio.SalvarAsync(B, d, false, null));
    }

    [FatoBanco]
    public async Task Clinica_guarda_e_tira_a_logo()
    {
        var (d, _) = await ClinicaRepositorio.ObterAsync(B);
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3];
        d.VersaoLinha = await ClinicaRepositorio.SalvarAsync(B, d, true, new LogoClinica(png, "image/png"));
        Assert.Equal(png, (await ClinicaRepositorio.ObterAsync(B)).Logo!.Bytes);
        await ClinicaRepositorio.SalvarAsync(B, d, true, null);
        Assert.Null((await ClinicaRepositorio.ObterAsync(B)).Logo);
    }

    [FatoBanco]
    public async Task Exame_com_estruturas_edicao_desativacao_e_conflito()
    {
        var nome = Unico("Exame teste");
        var id = await ExamesRepositorio.SalvarAsync(B, new Exame
        {
            Nome = nome, Preco = 150m, Custo = 4m, DuracaoMin = 20, Preparo = "Jejum de 8 horas.", ConclusaoNormal = "Normal.",
            Estruturas = [new() { Nome = "Fígado", TextoNormal = "normal." }, new() { Nome = "Baço", TextoNormal = "normal." }, new()],
        });
        var e = (await ExamesRepositorio.ObterAsync(B, id))!;
        Assert.StartsWith("EX-", e.Codigo);
        Assert.Equal(["Fígado", "Baço"], e.Estruturas.Select(s => s.Nome));   // linha em branco não grava

        // Edita: inverte a ordem e desativa o Baço
        var editado = e with
        {
            Preco = 160m,
            Estruturas = [e.Estruturas[1] with { Ativo = false }, e.Estruturas[0]],
        };
        await ExamesRepositorio.SalvarAsync(B, editado);
        var r = (await ExamesRepositorio.ObterAsync(B, id))!;
        Assert.Equal(160m, r.Preco);
        Assert.Equal([("Baço", false), ("Fígado", true)], r.Estruturas.Select(s => (s.Nome, s.Ativo)));
        Assert.Equal(1, (await ExamesRepositorio.ListarAsync(B, false)).Single(x => x.Id == id).Estruturas);

        // Mesma edição de novo, com a versão velha → conflito
        await Assert.ThrowsAsync<ConflitoEdicaoException>(() => ExamesRepositorio.SalvarAsync(B, editado));

        // Nome repetido entre os ativos
        await Assert.ThrowsAsync<RegraNegocioException>(() => ExamesRepositorio.SalvarAsync(B, new Exame { Nome = nome.ToUpperInvariant(), Preco = 1 }));

        // Desativar tira da lista padrão, mas o exame continua no banco
        await Linhas.AlternarAtivoAsync(B, "exames", id, r.VersaoLinha, false);
        Assert.DoesNotContain(await ExamesRepositorio.ListarAsync(B, false), x => x.Id == id);
        Assert.Contains(await ExamesRepositorio.ListarAsync(B, true), x => x.Id == id && !x.Ativo);
    }

    [FatoBanco]
    public async Task Usuario_novo_login_unico_nova_senha_e_desativar()
    {
        var login = ("t" + Guid.NewGuid().ToString("N"))[..12];
        var codigo = await UsuariosRepositorio.InserirAsync(B, "Pessoa Teste", login, 2, "provisoria1", 8);
        Assert.StartsWith("USR-", codigo);

        await Assert.ThrowsAsync<RegraNegocioException>(() =>
            UsuariosRepositorio.InserirAsync(B, "Outra", login.ToUpperInvariant(), 2, "provisoria1", 8));
        await Assert.ThrowsAsync<RegraNegocioException>(() =>
            UsuariosRepositorio.InserirAsync(B, "Curta", login + "x", 2, "123", 8));

        var u = (await UsuariosRepositorio.ListarAsync(B, false)).Single(x => x.Login == login);
        Assert.True(u.TrocarSenha);
        Assert.Equal("Recepção", u.PerfilNome);

        var v = await UsuariosRepositorio.DefinirSenhaProvisoriaAsync(B, u.Id, u.VersaoLinha, RegrasUsuarios.GerarSenhaProvisoria());
        await UsuariosRepositorio.AlternarAtivoAsync(B, u with { VersaoLinha = v }, false, usuarioLogadoId: 0);
        Assert.DoesNotContain(await UsuariosRepositorio.ListarAsync(B, false), x => x.Id == u.Id);
    }

    [FatoBanco]
    public async Task Administrador_principal_nao_e_desativado()
    {
        var adm = (await UsuariosRepositorio.ListarAsync(B, true)).Single(u => u.Id == 0);
        var ex = await Assert.ThrowsAsync<RegraNegocioException>(() => UsuariosRepositorio.AlternarAtivoAsync(B, adm, false, 99));
        Assert.Contains("principal", ex.Message);
    }

    [FatoBanco]
    public async Task Perfil_novo_nunca_recebe_usuarios_e_perfis()
    {
        var nome = Unico("Perfil");
        var id = await PerfisRepositorio.InserirAsync(B, nome, "teste");
        Assert.Empty(await PerfisRepositorio.PermissoesAsync(B, id));

        var p = (await PerfisRepositorio.ListarAsync(B, false)).Single(x => x.Id == id);
        var v = await PerfisRepositorio.SalvarPermissoesAsync(B, p, [Permissoes.AgVer, Permissoes.CfgUsuarios]);
        Assert.Equal([Permissoes.AgVer], await PerfisRepositorio.PermissoesAsync(B, id));

        await Assert.ThrowsAsync<ConflitoEdicaoException>(() => PerfisRepositorio.SalvarPermissoesAsync(B, p, []));
        await Assert.ThrowsAsync<RegraNegocioException>(() => PerfisRepositorio.InserirAsync(B, nome.ToLowerInvariant(), null));

        await PerfisRepositorio.AlternarAtivoAsync(B, p with { VersaoLinha = v }, false);
        Assert.DoesNotContain(await PerfisRepositorio.ListarAsync(B, false), x => x.Id == id);

        var adm = (await PerfisRepositorio.ListarAsync(B, false)).Single(x => x.Id == 0);
        await Assert.ThrowsAsync<RegraNegocioException>(() => PerfisRepositorio.SalvarPermissoesAsync(B, adm, []));
    }

    [FatoBanco]
    public async Task Horario_grava_a_semana_sem_apagar_e_volta_igual()
    {
        // Compara só os blocos gravados (dia sem expediente não guarda horário)
        static List<BlocoHorario> Blocos(IEnumerable<DiaTrabalho> semana) => semana.SelectMany(d => d.Blocos()).ToList();
        static async Task<List<BlocoHorario>> NoBanco() => (await HorarioRepositorio.ListarAsync(B)).Select(l => l.Bloco).ToList();

        // Ponto de partida conhecido: o horário dos dados iniciais (seg–sex 13h–17h)
        var original = GradeSemanal.OrdemTela
            .Select(d => new DiaTrabalho(d, d is >= 1 and <= 5, new(13, 0), new(17, 0))).ToList();
        await HorarioRepositorio.SalvarAsync(B, original, await HorarioRepositorio.ListarAsync(B));
        var lidos = await HorarioRepositorio.ListarAsync(B);
        Assert.Equal(Blocos(original), await NoBanco());

        var comercial = GradeSemanal.PresetComercial(original);
        await HorarioRepositorio.SalvarAsync(B, comercial, lidos);
        var depois = await HorarioRepositorio.ListarAsync(B);
        Assert.Equal(Blocos(comercial), depois.Select(l => l.Bloco));

        // Outro computador, ainda com a leitura antiga, muda a segunda-feira → conflito e nada gravado
        var outra = original.Select(d => d.DiaSemana == 1 ? new DiaTrabalho(1, true, new(14, 0), new(17, 0)) : d).ToList();
        await Assert.ThrowsAsync<ConflitoEdicaoException>(() => HorarioRepositorio.SalvarAsync(B, outra, lidos));
        Assert.Equal(Blocos(comercial), await NoBanco());

        // Volta ao original a partir da leitura atual
        await HorarioRepositorio.SalvarAsync(B, original, depois);
        Assert.Equal(Blocos(original), await NoBanco());
    }

    [FatoBanco]
    public async Task Excecoes_fechado_urgencia_e_desativar()
    {
        var data = new DateOnly(2099, 12, 25);
        var motivo = Unico("Natal");
        var id = await ExcecoesRepositorio.InserirAsync(B, data, TiposExcecao.Fechado, new(8, 0), new(12, 0), motivo);
        var x = (await ExcecoesRepositorio.ListarAsync(B, data, false)).Single(e => e.Id == id);
        Assert.Null(x.Inicio);   // fechado = dia todo

        await Assert.ThrowsAsync<RegraNegocioException>(() =>
            ExcecoesRepositorio.InserirAsync(B, data, TiposExcecao.Urgencia, new(12, 0), new(8, 0), null));
        var urg = await ExcecoesRepositorio.InserirAsync(B, data, TiposExcecao.Urgencia, new(8, 0), new(12, 0), "plantão");
        Assert.Contains(await ExcecoesRepositorio.ListarAsync(B, data, false), e => e.Id == urg && e.Tipo == TiposExcecao.Urgencia);

        await Linhas.AlternarAtivoAsync(B, "excecoes_agenda", id, x.VersaoLinha, false);
        Assert.DoesNotContain(await ExcecoesRepositorio.ListarAsync(B, data, false), e => e.Id == id);
        Assert.Contains(await ExcecoesRepositorio.ListarAsync(B, data, true), e => e.Id == id && !e.Ativo);
    }

    [FatoBanco]
    public async Task Configuracoes_atualiza_e_cria_chave_sem_on_conflict()
    {
        var chave = "teste." + Guid.NewGuid().ToString("N")[..8];
        await ConfiguracoesRepositorio.SalvarAsync(B, new Dictionary<string, string> { [chave] = "1" });
        await ConfiguracoesRepositorio.SalvarAsync(B, new Dictionary<string, string> { [chave] = "2" });
        var c = await ConfiguracoesRepositorio.ObterAsync(B);
        Assert.Equal("2", c[chave]);
        var p = PoliticaAcesso.De(c);
        Assert.Equal(8, p.SenhaMinima);   // chave criada pela V003
    }

    [FatoBanco]
    public async Task Estacao_conectada_aparece_e_sai_ao_encerrar()
    {
        await using var con = await B.AbrirAsync();
        await using var c = new NpgsqlCommand("""
            WITH upd AS (UPDATE econ.estacoes SET ultimo_acesso_em = now() WHERE upper(nome_pc) = 'TESTES' RETURNING id),
                 ins AS (INSERT INTO econ.estacoes (nome_pc) SELECT 'TESTES' WHERE NOT EXISTS (SELECT 1 FROM upd) RETURNING id)
            INSERT INTO econ.sessoes (usuario_id, estacao_id) SELECT 0, id FROM (SELECT id FROM upd UNION ALL SELECT id FROM ins) e RETURNING id
            """, con);
        var sessao = (long)(await c.ExecuteScalarAsync())!;
        await EstacoesRepositorio.SinalAsync(B, sessao);
        Assert.Contains(await EstacoesRepositorio.ConectadasAsync(B), e => e.SessaoId == sessao && e.Computador == "TESTES");

        await using var fim = new NpgsqlCommand("UPDATE econ.sessoes SET encerrada_em = now() WHERE id = @id", con);
        fim.Parameters.AddWithValue("id", sessao);
        await fim.ExecuteNonQueryAsync();
        Assert.DoesNotContain(await EstacoesRepositorio.ConectadasAsync(B), e => e.SessaoId == sessao);
    }
}

[CollectionDefinition("banco", DisableParallelization = true)]
public class ColecaoBanco;
