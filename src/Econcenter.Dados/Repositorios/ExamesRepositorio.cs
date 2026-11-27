using Econcenter.Core.Dominio;
using Econcenter.Core.Laudo;
using Npgsql;
using NpgsqlTypes;

namespace Econcenter.Dados.Repositorios;

public sealed record ModeloResumo(long Id, string Nome, bool Padrao);

public sealed record ExameLista(long Id, string Codigo, string Nome, int DuracaoMin, decimal Preco, string? Preparo, bool Avulso,
                                bool Ativo, int VersaoLinha, IReadOnlyList<ModeloResumo> Modelos)
{
    /// <summary>Preço 0 = "a definir" (exames novos que vieram dos modelos da médica).</summary>
    public bool SemPreco => Preco == 0;
}

// ---------------------------------------------------------------------------------------------
// Edição no pop-up do exame. Classes mutáveis: a tela edita direto e o Salvar grava tudo de uma vez.
// ---------------------------------------------------------------------------------------------

public sealed class LinhaModeloEdicao
{
    public long? Id { get; set; }
    public int VersaoLinha { get; set; }
    public long? FraseId { get; set; }
    public string Texto { get; set; } = "";
    public List<CampoLaudo> Campos { get; set; } = [];
    /// <summary>false = linha opcional: vem desmarcada no laudo.</summary>
    public bool ImpressaPadrao { get; set; } = true;
    /// <summary>Importada com "a/b/c": a médica pode transformar em campo de escolha.</summary>
    public bool Revisar { get; set; }
    public bool Ativo { get; set; } = true;

    // Estado da tela (não vai para o banco)
    public bool Editando { get; set; }
    public bool Nova { get; set; }
    public bool GuardarNasPalavras { get; set; }
    public (string Texto, List<CampoLaudo> Campos)? Original { get; set; }
}

public sealed class EstruturaModeloEdicao
{
    public long? Id { get; set; }
    public int VersaoLinha { get; set; }
    public long? EstruturaId { get; set; }
    public string Nome { get; set; } = "";
    public string? TituloImpresso { get; set; }
    public bool Ativo { get; set; } = true;
    public List<LinhaModeloEdicao> Linhas { get; set; } = [];

    /// <summary>Adicionada nesta edição: pode ser removida de vez (ainda não foi gravada).</summary>
    public bool AdicionadaAgora => Id is null;
}

public sealed class ModeloEdicao
{
    public long? Id { get; set; }
    public int VersaoLinha { get; set; }
    public string Nome { get; set; } = "Padrão";
    public bool Padrao { get; set; }
    public string? Titulo { get; set; }
    public string? Tecnica { get; set; }
    public string? Conclusao { get; set; }
    public string? Rodape { get; set; }
    public bool Ativo { get; set; } = true;
    public List<EstruturaModeloEdicao> Estruturas { get; set; } = [];

    public int EstruturasAtivas => Estruturas.Count(e => e.Ativo);
    public int LinhasAtivas => Estruturas.Where(e => e.Ativo).Sum(e => e.Linhas.Count(l => l.Ativo));

    public const string TecnicaPadrao = "Exame realizado com transdutor convexo multifrequencial de alta resolução";
    public const string ConclusaoPadrao = "Exame ultrassonográfico dentro dos limites da normalidade.";
    public const string RodapePadrao = "*Obrigado por referir este paciente.";

    /// <summary>Cópia para "+ Cópia do modelo aberto": tudo novo (sem ids), não é padrão.</summary>
    public ModeloEdicao Copiar(string nome) => new()
    {
        Nome = nome, Titulo = Titulo, Tecnica = Tecnica, Conclusao = Conclusao, Rodape = Rodape,
        Estruturas = Estruturas.Select(e => new EstruturaModeloEdicao
        {
            EstruturaId = e.EstruturaId, Nome = e.Nome, TituloImpresso = e.TituloImpresso, Ativo = e.Ativo,
            Linhas = e.Linhas.Where(l => !l.Editando || !l.Nova).Select(l => new LinhaModeloEdicao
            {
                FraseId = l.FraseId, Texto = l.Original?.Texto ?? l.Texto, Campos = [.. l.Original?.Campos ?? l.Campos],
                ImpressaPadrao = l.ImpressaPadrao, Revisar = l.Revisar, Ativo = l.Ativo,
            }).ToList(),
        }).ToList(),
    };
}

public sealed class ExameEdicao
{
    public long? Id { get; set; }
    public string Codigo { get; set; } = "";
    public int VersaoLinha { get; set; }
    public string Nome { get; set; } = "";
    public string Duracao { get; set; } = "20";
    public string Preco { get; set; } = "";
    public string? Preparo { get; set; }
    public string? CodigoTuss { get; set; }
    public List<ModeloEdicao> Modelos { get; set; } = [];

    public static ExameEdicao Novo() => new()
    {
        Modelos =
        [
            new ModeloEdicao
            {
                Nome = "Padrão", Padrao = true, Titulo = "ULTRASSONOGRAFIA ", Tecnica = ModeloEdicao.TecnicaPadrao,
                Conclusao = ModeloEdicao.ConclusaoPadrao, Rodape = ModeloEdicao.RodapePadrao,
            },
        ],
    };

    public bool TemLinhaEmEdicao => Modelos.Any(m => m.Estruturas.Any(e => e.Linhas.Any(l => l.Editando)));

    /// <summary>Mensagem para a tela, ou null se puder salvar.</summary>
    public string? Validar(out int duracao, out decimal preco)
    {
        duracao = 0;
        preco = 0;
        if (string.IsNullOrWhiteSpace(Nome) || string.IsNullOrWhiteSpace(Preco) || !Dinheiro.TentarLer(Preco, out preco))
            return "Preencha pelo menos o nome e o preço (ex.: 180,00).";
        if (!int.TryParse(Duracao, out duracao) || duracao is < 5 or > 240) return "A duração vai de 5 a 240 minutos (é só uma estimativa).";
        if (TemLinhaEmEdicao) return "Conclua ou cancele as linhas em edição antes de salvar.";
        var ativos = Modelos.Where(m => m.Ativo).ToList();
        if (ativos.Count == 0) return "O exame precisa de pelo menos um modelo de laudo ativo.";
        if (ativos.Any(m => string.IsNullOrWhiteSpace(m.Nome))) return "Dê um nome a cada modelo.";
        if (ativos.GroupBy(m => m.Nome.Trim(), StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1)) return "Dois modelos ativos estão com o mesmo nome.";
        if (Modelos.SelectMany(m => m.Estruturas).SelectMany(e => e.Linhas).Any(l => l.Texto.Length > TextoLaudo.LimiteCaracteres * 2))
            return "Há uma linha muito longa. Divida em duas.";
        return null;
    }
}

/// <summary>Tela Exames → "Exames e modelos": exame, modelos de laudo, estruturas e linhas.</summary>
public static class ExamesRepositorio
{
    public static async Task<List<ExameLista>> ListarAsync(BancoEconcenter banco, bool incluirDesativados, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        var modelos = new Dictionary<long, List<ModeloResumo>>();
        await using (var c = Sql.Cmd(con, "SELECT exame_id, id, nome, padrao FROM econ.exame_modelos WHERE ativo ORDER BY padrao DESC, ordem, id"))
        await using (var r = await c.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
            {
                var exame = r.GetInt64(0);
                if (!modelos.TryGetValue(exame, out var l)) modelos[exame] = l = [];
                l.Add(new(r.GetInt64(1), r.GetString(2), r.GetBoolean(3)));
            }

        await using var cmd = Sql.Cmd(con, """
            SELECT id, codigo, nome, duracao_estimada_min, preco_particular, preparo, avulso, ativo, versao_linha
              FROM econ.exames WHERE @todos OR ativo ORDER BY ativo DESC, id
            """, ("todos", incluirDesativados));
        await using var rd = await cmd.ExecuteReaderAsync(ct);
        var lista = new List<ExameLista>();
        while (await rd.ReadAsync(ct))
            lista.Add(new(rd.GetInt64(0), rd.GetString(1), rd.GetString(2), rd.GetInt16(3), rd.GetDecimal(4), rd.Texto(5),
                          rd.GetBoolean(6), rd.GetBoolean(7), rd.GetInt32(8), modelos.GetValueOrDefault(rd.GetInt64(0)) ?? []));
        return lista;
    }

    /// <summary>Exame com todos os modelos ativos (padrão primeiro, depois a ordem), estruturas e linhas.</summary>
    public static async Task<ExameEdicao?> ObterAsync(BancoEconcenter banco, long id, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        ExameEdicao? e = null;
        await using (var c = Sql.Cmd(con, """
            SELECT id, codigo, nome, duracao_estimada_min, preco_particular, preparo, codigo_tuss, versao_linha, avulso
              FROM econ.exames WHERE id = @id
            """, ("id", id)))
        await using (var r = await c.ExecuteReaderAsync(ct))
            if (await r.ReadAsync(ct))
                e = new ExameEdicao
                {
                    Id = r.GetInt64(0), Codigo = r.GetString(1), Nome = r.GetString(2), Duracao = r.GetInt16(3).ToString(),
                    Preco = r.GetDecimal(4) == 0 ? "" : Dinheiro.Formatar(r.GetDecimal(4)),
                    Preparo = r.Texto(5), CodigoTuss = r.Texto(6), VersaoLinha = r.GetInt32(7),
                };
        if (e is null) return null;

        var modelos = new Dictionary<long, ModeloEdicao>();
        await using (var c = Sql.Cmd(con, """
            SELECT id, versao_linha, nome, padrao, titulo_laudo, linha_tecnica, conclusao_normal, rodape
              FROM econ.exame_modelos WHERE exame_id = @id AND ativo ORDER BY ordem, id
            """, ("id", id)))
        await using (var r = await c.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
            {
                var m = new ModeloEdicao
                {
                    Id = r.GetInt64(0), VersaoLinha = r.GetInt32(1), Nome = r.GetString(2), Padrao = r.GetBoolean(3),
                    Titulo = r.Texto(4), Tecnica = r.Texto(5), Conclusao = r.Texto(6), Rodape = r.Texto(7),
                };
                modelos[m.Id!.Value] = m;
                e.Modelos.Add(m);
            }

        var estruturas = new Dictionary<long, EstruturaModeloEdicao>();
        await using (var c = Sql.Cmd(con, """
            SELECT s.id, s.versao_linha, s.modelo_id, s.estrutura_id, coalesce(es.nome, s.nome), s.titulo_impresso, s.ativo
              FROM econ.exame_estruturas s
              JOIN econ.exame_modelos m ON m.id = s.modelo_id AND m.ativo
              LEFT JOIN econ.estruturas es ON es.id = s.estrutura_id
             WHERE m.exame_id = @id
             ORDER BY s.modelo_id, s.ordem, s.id
            """, ("id", id)))
        await using (var r = await c.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
            {
                var s = new EstruturaModeloEdicao
                {
                    Id = r.GetInt64(0), VersaoLinha = r.GetInt32(1), EstruturaId = r.IsDBNull(3) ? null : r.GetInt64(3),
                    Nome = r.GetString(4), TituloImpresso = r.Texto(5), Ativo = r.GetBoolean(6),
                };
                estruturas[s.Id!.Value] = s;
                modelos[r.GetInt64(2)].Estruturas.Add(s);
            }

        await using (var c = Sql.Cmd(con, """
            SELECT l.id, l.versao_linha, l.exame_estrutura_id, l.frase_id, l.texto, l.campos::text, l.impressa_padrao, l.revisar, l.ativo
              FROM econ.modelo_linhas l
              JOIN econ.exame_estruturas s ON s.id = l.exame_estrutura_id
              JOIN econ.exame_modelos m ON m.id = s.modelo_id AND m.ativo
             WHERE m.exame_id = @id
             ORDER BY l.exame_estrutura_id, l.ordem, l.id
            """, ("id", id)))
        await using (var r = await c.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
                estruturas[r.GetInt64(2)].Linhas.Add(new LinhaModeloEdicao
                {
                    Id = r.GetInt64(0), VersaoLinha = r.GetInt32(1), FraseId = r.IsDBNull(3) ? null : r.GetInt64(3),
                    Texto = r.GetString(4), Campos = [.. CampoLaudo.LerLista(r.GetString(5))], ImpressaPadrao = r.GetBoolean(6),
                    Revisar = r.GetBoolean(7), Ativo = r.GetBoolean(8),
                });

        // Padrão primeiro, depois a ordem (como no seletor do Laudo)
        e.Modelos = [.. e.Modelos.OrderByDescending(m => m.Padrao)];
        return e;
    }

    /// <summary>
    /// "Salvar exame e modelos": tudo numa transação, com trava otimista em cada linha já gravada.
    /// Ao salvar um exame "adicionado no balcão", ele deixa de ser avulso. Retorna o id.
    /// </summary>
    public static async Task<long> SalvarAsync(BancoEconcenter banco, ExameEdicao e, CancellationToken ct = default)
    {
        if (e.Validar(out var duracao, out var preco) is { } erro) throw new RegraNegocioException(erro);
        await using var con = await banco.AbrirAsync(ct);

        if (await Sql.ScalarAsync<long>(con, null,
                "SELECT count(*) FROM econ.exames WHERE ativo AND econ.sem_acento(nome) = econ.sem_acento(@n) AND (@id::bigint IS NULL OR id <> @id::bigint)",
                ct, ("n", e.Nome.Trim()), ("id", e.Id)) > 0)
            throw new RegraNegocioException("Já existe um exame ativo com esse nome.");

        // Se algo falhar no meio, a tela volta ao estado de antes (ids de linhas não gravadas não podem ficar)
        var antes = Fotografar(e);
        try
        {
            return await GravarAsync(con, e, duracao, preco, ct);
        }
        catch
        {
            antes();
            throw;
        }
    }

    private static Action Fotografar(ExameEdicao e)
    {
        var modelos = e.Modelos.Select(m => (m, m.Id)).ToList();
        var estruturas = e.Modelos.SelectMany(m => m.Estruturas).Select(s => (s, s.Id)).ToList();
        var linhas = e.Modelos.SelectMany(m => m.Estruturas).SelectMany(s => s.Linhas).Select(l => (l, l.Id, l.FraseId, l.GuardarNasPalavras)).ToList();
        return () =>
        {
            foreach (var (m, id) in modelos) m.Id = id;
            foreach (var (s, id) in estruturas) s.Id = id;
            foreach (var (l, id, frase, guardar) in linhas) (l.Id, l.FraseId, l.GuardarNasPalavras) = (id, frase, guardar);
        };
    }

    private static async Task<long> GravarAsync(NpgsqlConnection con, ExameEdicao e, int duracao, decimal preco, CancellationToken ct)
    {
        await using var tx = await con.BeginTransactionAsync(ct);
        (string, object?)[] campos =
        [
            ("n", e.Nome.Trim()), ("tuss", Sql.Nulo(e.CodigoTuss)), ("dur", (short)duracao), ("preco", preco), ("prep", Sql.Nulo(e.Preparo)),
        ];
        long exameId;
        if (e.Id is null)
            exameId = (await Sql.ScalarAsync<long?>(con, tx, """
                INSERT INTO econ.exames (nome, codigo_tuss, duracao_estimada_min, preco_particular, preparo)
                VALUES (@n, @tuss, @dur, @preco, @prep) RETURNING id
                """, ct, campos))!.Value;
        else
        {
            exameId = e.Id.Value;
            if (await Sql.ExecAsync(con, tx, """
                    UPDATE econ.exames SET nome = @n, codigo_tuss = @tuss, duracao_estimada_min = @dur, preco_particular = @preco,
                           preparo = @prep, avulso = false
                     WHERE id = @id AND versao_linha = @v
                    """, ct, [.. campos, ("id", exameId), ("v", e.VersaoLinha)]) == 0)
                throw new ConflitoEdicaoException("exames", exameId);
        }

        // Exatamente um padrão entre os ativos
        var ativos = e.Modelos.Where(m => m.Ativo).ToList();
        var padrao = ativos.FirstOrDefault(m => m.Padrao) ?? ativos[0];

        // 1º tira o "padrão" de todos (índice único de padrão por exame), depois marca o escolhido
        short ordem = 0;
        foreach (var m in e.Modelos)
        {
            (string, object?)[] pm =
            [
                ("n", m.Nome.Trim()), ("tit", Sql.Nulo(m.Titulo)), ("tec", Sql.Nulo(m.Tecnica)), ("concl", Sql.Nulo(m.Conclusao)),
                ("rod", Sql.Nulo(m.Rodape)), ("o", ordem++), ("a", m.Ativo),
            ];
            if (m.Id is null)
                m.Id = (await Sql.ScalarAsync<long?>(con, tx, """
                    INSERT INTO econ.exame_modelos (exame_id, nome, padrao, titulo_laudo, linha_tecnica, conclusao_normal, rodape, ordem, ativo)
                    VALUES (@e, @n, false, @tit, @tec, @concl, @rod, @o, @a) RETURNING id
                    """, ct, [.. pm, ("e", exameId)]))!.Value;
            else if (await Sql.ExecAsync(con, tx, """
                    UPDATE econ.exame_modelos SET nome = @n, padrao = false, titulo_laudo = @tit, linha_tecnica = @tec,
                           conclusao_normal = @concl, rodape = @rod, ordem = @o, ativo = @a
                     WHERE id = @id AND exame_id = @e AND versao_linha = @v
                    """, ct, [.. pm, ("id", m.Id.Value), ("e", exameId), ("v", m.VersaoLinha)]) == 0)
                throw new ConflitoEdicaoException("exame_modelos", m.Id.Value);

            await SalvarEstruturasAsync(con, tx, exameId, m, ct);
        }
        await Sql.ExecAsync(con, tx, "UPDATE econ.exame_modelos SET padrao = true WHERE id = @id", ct, ("id", padrao.Id!.Value));

        await Notificar(con, tx, "exame_modelos", exameId, ct);
        await tx.CommitAsync(ct);
        return exameId;
    }

    private static async Task SalvarEstruturasAsync(NpgsqlConnection con, NpgsqlTransaction tx, long exameId, ModeloEdicao m, CancellationToken ct)
    {
        short ordem = 0;
        foreach (var s in m.Estruturas)
        {
            ordem++;
            if (s.Id is null)
                s.Id = (await Sql.ScalarAsync<long?>(con, tx, """
                    INSERT INTO econ.exame_estruturas (exame_id, modelo_id, estrutura_id, nome, texto_normal, titulo_impresso, ordem, ativo)
                    VALUES (@e, @m, @es, @n, '', @tit, @o, @a) RETURNING id
                    """, ct, ("e", exameId), ("m", m.Id!.Value), ("es", s.EstruturaId), ("n", s.Nome.Trim()),
                    ("tit", Sql.Nulo(s.TituloImpresso)), ("o", ordem), ("a", s.Ativo)))!.Value;
            else if (await Sql.ExecAsync(con, tx, """
                    UPDATE econ.exame_estruturas SET titulo_impresso = @tit, ordem = @o, ativo = @a
                     WHERE id = @id AND modelo_id = @m AND versao_linha = @v
                    """, ct, ("tit", Sql.Nulo(s.TituloImpresso)), ("o", ordem), ("a", s.Ativo), ("id", s.Id.Value),
                    ("m", m.Id!.Value), ("v", s.VersaoLinha)) == 0)
                throw new ConflitoEdicaoException("exame_estruturas", s.Id.Value);

            var ol = 0;
            foreach (var l in s.Linhas)
            {
                if (l.Id is null && string.IsNullOrWhiteSpace(l.Texto)) continue;   // linha nova vazia é descartada
                ol++;
                var camposJson = CampoLaudo.EscreverLista(TextoLaudo.CamposUsados(l.Texto, l.Campos));
                if (l.GuardarNasPalavras && s.EstruturaId is { } estruturaId && l.FraseId is null)
                {
                    l.FraseId = await Sql.ScalarAsync<long?>(con, tx, """
                        INSERT INTO econ.estrutura_frases (estrutura_id, texto, campos, ordem)
                        VALUES (@es, @t, @c, coalesce((SELECT max(ordem) FROM econ.estrutura_frases WHERE estrutura_id = @es), 0) + 1)
                        RETURNING id
                        """, ct, ("es", estruturaId), ("t", l.Texto.Trim()), ("c", Json(camposJson)));
                    l.GuardarNasPalavras = false;
                }
                (string, object?)[] p =
                [
                    ("t", l.Texto.Trim()), ("c", Json(camposJson)), ("imp", l.ImpressaPadrao), ("rev", l.Revisar), ("o", ol), ("a", l.Ativo),
                    ("f", l.FraseId),
                ];
                if (l.Id is null)
                    l.Id = (await Sql.ScalarAsync<long?>(con, tx, """
                        INSERT INTO econ.modelo_linhas (exame_estrutura_id, frase_id, texto, campos, impressa_padrao, revisar, ordem, ativo)
                        VALUES (@s, @f, @t, @c, @imp, @rev, @o, @a) RETURNING id
                        """, ct, [.. p, ("s", s.Id.Value)]))!.Value;
                else if (await Sql.ExecAsync(con, tx, """
                        UPDATE econ.modelo_linhas SET texto = @t, campos = @c, impressa_padrao = @imp, revisar = @rev, ordem = @o,
                               ativo = @a, frase_id = @f
                         WHERE id = @id AND exame_estrutura_id = @s AND versao_linha = @v
                        """, ct, [.. p, ("id", l.Id.Value), ("s", s.Id.Value), ("v", l.VersaoLinha)]) == 0)
                    throw new ConflitoEdicaoException("modelo_linhas", l.Id.Value);
            }
        }
    }

    /// <summary>Parâmetro jsonb (o texto vem do <see cref="CampoLaudo.EscreverLista"/>).</summary>
    internal static NpgsqlParameter Json(string json) => new() { Value = json, NpgsqlDbType = NpgsqlDbType.Jsonb };

    /// <summary>
    /// Avisa os outros computadores (LISTEN econ_mudancas) que os modelos/listas mudaram:
    /// a tela de Laudo aberta em outro computador recarrega o seletor de modelos e as listas.
    /// </summary>
    internal static async Task Notificar(NpgsqlConnection con, NpgsqlTransaction? tx, string tabela, long id, CancellationToken ct) =>
        await Sql.ExecAsync(con, tx, """
            SELECT pg_notify('econ_mudancas', json_build_object('tabela', @t::text, 'id', @id::text, 'acao', 'UPDATE',
                                                                'estacao', econ.estacao_atual())::text)
            """, ct, ("t", tabela), ("id", id));
}
