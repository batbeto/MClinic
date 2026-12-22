using Econcenter.Core.Laudo;

namespace Econcenter.Testes;

/// <summary>Onda 1: erros plantados não passam sem serem notados.</summary>
public class Onda1SaidaSeguraTestes
{
    [Theory]
    [InlineData("84999994321", "…-4321")]
    [InlineData("(84) 9 9999-4321", "…-4321")]
    [InlineData(null, "sem número")]
    public void Telefone_mascarado(string? t, string esperado) => Assert.Equal(esperado, SaidaSegura.TelefoneMascarado(t));

    [Theory]
    [InlineData("Rim direito de forma normal.", true)]
    [InlineData("Útero medindo 8,1 x 4,0 cm.", true)]
    [InlineData("Cisto de 12", true)]
    [InlineData("Fígado de forma normal.", false)]
    public void Lado_ou_numero_confirma_um_por_um(string texto, bool esperado) => Assert.Equal(esperado, SaidaSegura.ConfirmaUmaPorUma(texto));

    [Fact]
    public void Texto_antigo_tambem_conta_quando_a_sugestao_tira_uma_medida() =>
        Assert.True(SaidaSegura.ConfirmaUmaPorUma("Sem alterações.", "Cálculo de 0,5 cm."));

    private static LaudoParaMontar Laudo(string estrutura, string linha, string conclusao = "Exame normal.") => new()
    {
        Estruturas = [new(1, estrutura)],
        Linhas = [new LinhaParaMontar { EstruturaId = 1, Tipo = TipoLinha.Manual, Texto = linha }],
        Conclusao = conclusao,
    };

    [Fact]
    public void Lado_trocado_plantado_exige_ciencia()
    {
        var e = SaidaSegura.Conferir(10, "Rins", aberto: true, Laudo("Rim direito", "Cálculo no rim esquerdo."));
        Assert.True(e.PedeCiencia);
        Assert.False(SaidaSegura.PodeAssinar([e], new HashSet<long>()));
        Assert.True(SaidaSegura.PodeAssinar([e], new HashSet<long> { 10 }));
    }

    [Fact]
    public void Exame_nao_aberto_exige_ciencia_mesmo_sem_alerta()
    {
        var e = SaidaSegura.Conferir(11, "Abdome", aberto: false, Laudo("Fígado", "Forma normal."));
        Assert.Empty(e.Alertas);
        Assert.False(SaidaSegura.PodeAssinar([e], new HashSet<long>()));
    }

    [Fact]
    public void Exame_aberto_e_sem_alerta_assina_direto_e_destaca_medida()
    {
        var e = SaidaSegura.Conferir(12, "Abdome", aberto: true, Laudo("Baço", "Mede 10,2 cm."));
        Assert.True(SaidaSegura.PodeAssinar([e], new HashSet<long>()));
        Assert.Contains("10,2 cm", e.Destaques);
    }

    [Fact]
    public void Campo_vazio_vira_alerta() =>
        Assert.True(SaidaSegura.Conferir(13, "Abdome", true, Laudo("Baço", "Normal."), camposVazios: 2).PedeCiencia);
    [Fact]
    public void Aviso_de_nome_parecido_cita_o_outro_com_nascimento_e_ignora_o_mesmo_paciente()
    {
        var a = Econcenter.Core.Dominio.NomesParecidos.Avisos([(1L, "Maria Silva Souza", new DateOnly(1984, 12, 22)), (2L, "Maria Silva de Souza", null),
                                                              (1L, "Maria Silva Souza", null), (3L, "João Lima", null)]);
        Assert.Equal([1L, 2L], a.Keys.Order());
        Assert.Contains("Maria Silva Souza (22/12/1984)", a[2]);
    }

    [Fact]
    public void Trechos_destacam_numero_e_lado_sem_perder_texto()
    {
        const string t = "Cisto de 1,5 cm no rim esquerdo.";
        var p = Econcenter.Core.Laudo.TermosCriticos.Trechos(t);
        Assert.Equal(t, string.Concat(p.Select(x => x.Texto)));
        Assert.Equal(["1,5 cm", "esquerdo"], p.Where(x => x.Destaque).Select(x => x.Texto));
    }
    [Theory]
    [InlineData("Cálculo no rim D.")]
    [InlineData("Cisto no ovário E")]
    [InlineData("Ambos os rins normais.")]
    public void Lado_abreviado_ou_ambos_pede_confirmacao_uma_a_uma(string texto) =>
        Assert.True(Econcenter.Core.Laudo.SaidaSegura.ConfirmaUmaPorUma(texto));

    [Fact]
    public void Numero_com_milhar_e_intervalo_saem_inteiros()
    {
        string[] Medidas(string t) => [.. Econcenter.Core.Laudo.TermosCriticos.Encontrar(t)
            .Where(x => x.Tipo == Econcenter.Core.Laudo.TipoTermoCritico.Medida).Select(x => x.Texto)];
        Assert.Equal(["1.234,5 ml"], Medidas("Volume de 1.234,5 ml."));
        Assert.Equal(["1,5 a 2,0 cm"], Medidas("Mede de 1,5 a 2,0 cm."));
    }
    [Fact]
    public void Junior_e_Filho_contam_como_nome_parecido_e_o_sufixo_sozinho_nao()
    {
        Assert.True(Econcenter.Core.Dominio.NomesParecidos.Parecidos("João Silva", "João Silva Júnior"));
        Assert.False(Econcenter.Core.Dominio.NomesParecidos.Parecidos("José Silva Filho", "José Costa Filho"));
    }
}
