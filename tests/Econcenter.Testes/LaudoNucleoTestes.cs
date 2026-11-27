using Econcenter.Core.Laudo;

namespace Econcenter.Testes;

public class CampoLaudoTestes
{
    [Fact]
    public void Ida_e_volta_do_jsonb()
    {
        CampoLaudo[] campos =
        [
            new() { Chave = "c1", Rotulo = "Veia porta", Tipo = TipoCampo.Numero, Unidade = "cm", Vn = "até 1,2" },
            new() { Chave = "c2", Tipo = TipoCampo.Escolha, Opcoes = ["direito", "esquerdo"], Padrao = "direito" },
            new() { Chave = "c3", Tipo = TipoCampo.Texto },
        ];
        var json = CampoLaudo.EscreverLista(campos);
        Assert.Contains("\"tipo\":\"escolha\"", json);
        Assert.Contains("até 1,2", json);   // sem escapar acentos
        var lidos = CampoLaudo.LerLista(json);
        Assert.Equal(3, lidos.Count);
        Assert.Equal(campos[0], lidos[0]);
        Assert.Equal(["direito", "esquerdo"], lidos[1].Opcoes);
        Assert.Equal("direito", lidos[1].Padrao);
    }

    [Fact]
    public void Le_o_formato_gerado_pela_V005() =>
        Assert.Equal("cm", CampoLaudo.LerLista("""[{"chave": "c1", "tipo": "numero", "unidade": "cm"}]""")[0].Unidade);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("lixo")]
    [InlineData("{}")]
    public void Json_vazio_ou_invalido_vira_lista_vazia(string? json) => Assert.Empty(CampoLaudo.LerLista(json));

    [Fact]
    public void Opcoes_separadas_por_ponto_e_virgula() =>
        Assert.Equal(["normal", "aumentado", "diminuído"], CampoLaudo.OpcoesDeTexto(" normal; aumentado ;;diminuído "));
}

public class TextoLaudoTestes
{
    private static readonly CampoLaudo Num = new() { Chave = "c1", Tipo = TipoCampo.Numero, Unidade = "cm" };
    private static readonly CampoLaudo Esc = new() { Chave = "c2", Tipo = TipoCampo.Escolha, Opcoes = ["direito", "esquerdo"], Padrao = "direito" };
    private static Dictionary<string, string?> V(params (string, string?)[] p) => p.ToDictionary(x => x.Item1, x => x.Item2);

    [Fact]
    public void Preenche_campos_e_marca_vazios()
    {
        var t = "Rim {c2} mede {c1} cm.";
        Assert.Equal("Rim direito mede ____ cm.", TextoLaudo.Preencher(t, [Num, Esc], V()));
        Assert.Equal("Rim esquerdo mede 10,2 cm.", TextoLaudo.Preencher(t, [Num, Esc], V(("c1", " 10,2 "), ("c2", "esquerdo"))));
        Assert.Equal(1, TextoLaudo.ContarVazios(t, [Num, Esc], V()));
        Assert.Equal(0, TextoLaudo.ContarVazios(t, [Num, Esc], V(("c1", "3"))));
    }

    [Fact]
    public void Escolha_sem_padrao_fica_vazia()
    {
        var semPadrao = Esc with { Padrao = null };
        Assert.Equal("____", TextoLaudo.Preencher("{c2}", [semPadrao], V()));
    }

    [Fact]
    public void Inserir_campo_usa_o_proximo_cN_livre_e_poe_a_unidade()
    {
        var (t, c, cursor) = TextoLaudo.InserirCampo("Fígado mede. Veia {c1} cm.", 11, new CampoLaudo { Tipo = TipoCampo.Numero, Unidade = "cm" });
        Assert.Equal("c2", c.Chave);
        Assert.Equal("Fígado mede {c2} cm. Veia {c1} cm.", t);
        Assert.Equal("Fígado mede {c2} cm".Length, cursor);
    }

    [Fact]
    public void Inserir_campo_nao_repete_a_unidade_que_ja_esta_no_texto()
    {
        var (t, c, _) = TextoLaudo.InserirCampo("Mede  cm.", 5, new CampoLaudo { Tipo = TipoCampo.Numero, Unidade = "cm" });
        Assert.Equal("c1", c.Chave);
        Assert.Equal("Mede {c1} cm.", t);
    }

    [Fact]
    public void Inserir_campo_considera_os_campos_ja_cadastrados()
    {
        var (_, c, _) = TextoLaudo.InserirCampo("", 0, new CampoLaudo { Tipo = TipoCampo.Texto }, [Num]);
        Assert.Equal("c2", c.Chave);
    }

    [Fact]
    public void Tirar_campo_leva_a_unidade_junto()
    {
        Assert.Equal("Mede.", TextoLaudo.TirarCampo("Mede {c1} cm.", Num).Replace(" .", "."));
        Assert.Empty(TextoLaudo.CamposUsados("sem campos", [Num]));
    }

    [Theory]
    [InlineData("  presença de   cisto  simples ", "Presença de cisto simples.")]
    [InlineData("termina com ponto.", "Termina com ponto.")]
    [InlineData("pergunta?", "Pergunta?")]
    [InlineData("   ", "")]
    public void Normaliza_texto_digitado(string entrada, string esperado) => Assert.Equal(esperado, TextoLaudo.Normalizar(entrada));

    [Fact]
    public void Palavra_muito_longa_e_quebrada_a_cada_40()
    {
        var longa = new string('a', 95);
        var r = TextoLaudo.Normalizar(longa);
        Assert.All(r.TrimEnd('.').Split(' '), p => Assert.True(p.Length <= TextoLaudo.PalavraMaxima));
        Assert.Equal(95, r.Replace(" ", "").TrimEnd('.').Length);
    }

    [Fact]
    public void Contador_de_600() => Assert.Equal("5 de 600", TextoLaudo.Contador("abcde"));
}

public class MontadorLaudoTestes
{
    private static LinhaParaMontar L(long est, string texto, int ordem, bool impressa = true, bool removida = false,
                                     TipoLinha tipo = TipoLinha.Frase) =>
        new() { EstruturaId = est, Texto = texto, Ordem = ordem, Impressa = impressa, Removida = removida, Tipo = tipo };

    private static LaudoParaMontar Base(params LinhaParaMontar[] linhas) => new()
    {
        Titulo = "ULTRASSONOGRAFIA DO ABDOME TOTAL",
        Tecnica = "Exame realizado com transdutor convexo.",
        Estruturas = [new(1, "Fígado", Ordem: 1), new(2, "Baço", Ordem: 2)],
        Linhas = linhas,
        Conclusao = "exame dentro dos limites da normalidade",
        Rodape = "*Obrigado por referir este paciente.",
    };

    [Fact]
    public void Monta_na_ordem_da_folha()
    {
        var m = MontadorLaudo.Montar(Base(L(1, "Fígado normal.", 1), L(2, "Baço normal.", 1)) with
        {
            Linhas =
            [
                L(1, "Fígado normal.", 1), L(2, "Baço normal.", 1),
                new() { Posicao = PosicaoLinha.Inicio, Tipo = TipoLinha.Consideracao, Texto = "paciente em jejum" },
                new() { Posicao = PosicaoLinha.AntesConclusao, Tipo = TipoLinha.Consideracao, Texto = "sugere-se controle" },
            ],
        });
        Assert.Equal(
            [TipoBloco.Titulo, TipoBloco.Tecnica, TipoBloco.Consideracao, TipoBloco.TituloEstrutura, TipoBloco.Linha,
             TipoBloco.TituloEstrutura, TipoBloco.Linha, TipoBloco.Consideracao, TipoBloco.TituloConclusao, TipoBloco.Conclusao, TipoBloco.Rodape],
            m.Blocos.Select(b => b.Tipo));
        Assert.Equal("Paciente em jejum.", m.Blocos[2].Texto);
        Assert.Equal("FÍGADO", m.Blocos[3].Texto);
        Assert.Equal("Exame dentro dos limites da normalidade.", m.Blocos[9].Texto);
    }

    [Fact]
    public void Linha_desligada_nao_imprime_e_removida_nao_aparece()
    {
        var m = MontadorLaudo.Montar(Base(L(1, "Sai.", 1), L(1, "Desligada.", 2, impressa: false), L(1, "Removida.", 3, removida: true)));
        var textos = m.Blocos.Select(b => b.Texto).ToList();
        Assert.Contains("Sai.", textos);
        Assert.DoesNotContain("Desligada.", textos);
        Assert.DoesNotContain("Removida.", textos);
        Assert.DoesNotContain("Removida.", m.TextoFinal());
    }

    [Fact]
    public void Estrutura_desligada_ou_sem_linhas_impressas_nao_sai()
    {
        var l = Base(L(1, "Fígado normal.", 1), L(2, "Baço desligado.", 1, impressa: false));
        Assert.DoesNotContain(MontadorLaudo.Montar(l).Blocos, b => b.Texto == "BAÇO");

        var desligada = l with { Estruturas = [new(1, "Fígado", Impressa: false), new(2, "Baço")], Linhas = [L(1, "x.", 1), L(2, "y.", 1)] };
        Assert.DoesNotContain(MontadorLaudo.Montar(desligada).Blocos, b => b.Texto == "FÍGADO");

        var removida = desligada with { Estruturas = [new(1, "Fígado"), new(2, "Baço", Removida: true)] };
        Assert.DoesNotContain(MontadorLaudo.Montar(removida).Blocos, b => b.Texto is "BAÇO" or "y.");
    }

    [Fact]
    public void Escolha_usa_o_padrao_na_folha()
    {
        var linha = L(1, "Rim {c1} normal.", 1) with
        {
            Campos = [new() { Chave = "c1", Tipo = TipoCampo.Escolha, Opcoes = ["direito", "esquerdo"], Padrao = "direito" }],
        };
        Assert.Contains(MontadorLaudo.Montar(Base(linha)).Blocos, b => b.Texto == "Rim direito normal.");
    }

    [Fact]
    public void Consideracao_no_meio_da_estrutura_sai_no_lugar_certo()
    {
        var m = MontadorLaudo.Montar(Base(L(1, "Primeira.", 1), L(1, "observar   o lobo direito", 2, tipo: TipoLinha.Consideracao), L(1, "Terceira.", 3)));
        var figado = m.Blocos.Where(b => b.EstruturaId == 1).Select(b => (b.Tipo, b.Texto)).ToList();
        Assert.Equal([(TipoBloco.TituloEstrutura, "FÍGADO"), (TipoBloco.Linha, "Primeira."),
                      (TipoBloco.Consideracao, "Observar o lobo direito."), (TipoBloco.Linha, "Terceira.")], figado);
    }

    [Fact]
    public void Linha_digitada_e_normalizada_e_palavra_longa_quebrada()
    {
        var m = MontadorLaudo.Montar(Base(L(1, "texto   " + new string('x', 50), 1, tipo: TipoLinha.Manual)));
        var t = m.Blocos.Single(b => b.Tipo == TipoBloco.Linha).Texto;
        Assert.StartsWith("Texto x", t);
        Assert.EndsWith(".", t);
        Assert.All(t.Split(' '), p => Assert.True(p.TrimEnd('.').Length <= 40));
    }

    [Fact]
    public void Linhas_de_conclusao_substituem_a_conclusao_padrao()
    {
        var m = MontadorLaudo.Montar(Base(L(1, "x.", 1)) with
        {
            Linhas = [L(1, "x.", 1), new() { Posicao = PosicaoLinha.Conclusao, Tipo = TipoLinha.Manual, Texto = "esteatose hepática leve" }],
        });
        Assert.Equal(["Esteatose hepática leve."], m.Blocos.Where(b => b.Tipo == TipoBloco.Conclusao).Select(b => b.Texto));
    }

    [Fact]
    public void Texto_final_tem_tudo_que_sai_na_folha()
    {
        var t = MontadorLaudo.Montar(Base(L(1, "Fígado normal.", 1))).TextoFinal();
        Assert.Contains("ULTRASSONOGRAFIA DO ABDOME TOTAL", t);
        Assert.Contains("FÍGADO", t);
        Assert.Contains("CONCLUSÃO", t);
        Assert.EndsWith("*Obrigado por referir este paciente.", t);
    }
}

public class EstimadorPaginaTestes
{
    /// <summary>Abdome total "padrão": 7 estruturas com o laudo normal da médica (~2 a 4 frases cada).</summary>
    internal static LaudoParaMontar AbdomeTotalPadrao()
    {
        string[] nomes = ["Fígado", "Vesícula biliar", "Vias biliares", "Pâncreas", "Baço", "Rins", "Bexiga"];
        int[] frases = [4, 2, 1, 2, 3, 4, 2];
        const string frase = "Dimensões normais, contornos regulares e ecotextura homogênea, sem lesões focais ou difusas.";
        var linhas = new List<LinhaParaMontar>();
        for (var i = 0; i < nomes.Length; i++)
            for (var j = 0; j < frases[i]; j++)
                linhas.Add(new() { EstruturaId = i, Texto = frase, Ordem = j });
        return new()
        {
            Titulo = "ULTRASSONOGRAFIA DO ABDOME TOTAL",
            Tecnica = "Exame realizado com transdutor convexo multifrequencial de alta resolução.",
            Estruturas = nomes.Select((n, i) => new EstruturaParaMontar(i, n, Ordem: i)).ToList(),
            Linhas = linhas,
            Conclusao = "Exame ultrassonográfico do abdome total dentro dos limites da normalidade.",
            Rodape = "*Obrigado por referir este paciente.",
        };
    }

    [Fact]
    public void Abdome_total_padrao_cabe_em_uma_pagina()
    {
        var e = EstimadorPagina.Estimar(AbdomeTotalPadrao());
        Assert.True(e.DuasColunas);
        Assert.Equal(1, e.Paginas);
        Assert.InRange(e.Percentual, 40, 100);
        Assert.StartsWith("Cabe em 1 página", e.Texto);
    }

    [Fact]
    public void Muitas_consideracoes_passam_de_uma_pagina_e_avisam()
    {
        var l = AbdomeTotalPadrao();
        var extra = Enumerable.Range(0, 12).Select(i => new LinhaParaMontar
        {
            Posicao = PosicaoLinha.AntesConclusao, Tipo = TipoLinha.Consideracao, Texto = new string('a', 30) + " " + new string('b', 500), Ordem = i,
        });
        var e = EstimadorPagina.Estimar(l with { Linhas = [.. l.Linhas, .. extra] });
        Assert.True(e.PassaDeUmaPagina);
        Assert.True(e.Paginas >= 2);
        Assert.Contains("Continuação", e.Texto);
    }

    [Fact]
    public void Ate_tres_estruturas_usa_uma_coluna() =>
        Assert.False(EstimadorPagina.Estimar(AbdomeTotalPadrao() with
        {
            Estruturas = AbdomeTotalPadrao().Estruturas.Take(3).ToList(),
        }).DuasColunas);
}
