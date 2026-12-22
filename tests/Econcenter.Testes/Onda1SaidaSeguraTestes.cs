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
}
