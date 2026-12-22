using Econcenter.Core.Dominio;
using Econcenter.Core.Laudo;
using Npgsql;

namespace Econcenter.Dados.Repositorios;

// =====================================================================================
// Fase 3 — Laudo estruturado. Um laudo por exame do atendimento (laudos), com as estruturas
// (laudo_estruturas) e as linhas (laudo_linhas) copiadas do modelo escolhido em Exames.
// Nada é apagado: linha/estrutura incluída por engano fica "removida"; trocar o modelo
// marca as antigas como removidas e copia as novas.
// =====================================================================================

public static class StatusLaudo
{
    // Os mesmos valores do ciclo (Core/Laudo/CicloLaudo.cs), conferidos também pelo banco (V014).
    public const string Rascunho = CicloLaudo.Rascunho;
    public const string Pronto = CicloLaudo.Pronto;
    public const string ComMedica = CicloLaudo.ComMedica;
    public const string Assinado = CicloLaudo.Assinado;
    public const string Entregue = CicloLaudo.Entregue;

    public static string Rotulo(string s) => s switch
    {
        Rascunho => "em andamento",
        Pronto => "pronto",
        ComMedica => "com a médica",
        Assinado => "assinado",
        Entregue => "entregue",
        _ => s,
    };

    public static bool Fechado(string s) => s is Pronto or ComMedica or Assinado or Entregue;
}

public sealed class LinhaLaudoEdicao
{
    public long? Id { get; set; }
    public PosicaoLinha Posicao { get; set; } = PosicaoLinha.Estrutura;
    public TipoLinha Tipo { get; set; } = TipoLinha.Frase;
    public long? ModeloLinhaId { get; set; }
    public long? FraseId { get; set; }
    public string Texto { get; set; } = "";
    public List<CampoLaudo> Campos { get; set; } = [];
    public Dictionary<string, string?> Valores { get; set; } = [];
    public bool Impressa { get; set; } = true;
    public bool Removida { get; set; }
    /// <summary>Conclusão sugerida pela palavra-chave (vem da biblioteca; não é gravada na linha).</summary>
    public string? ConclusaoSugerida { get; set; }
    /// <summary>Estado da tela: editando o texto da linha.</summary>
    public bool Editando { get; set; }

    public LinhaParaMontar ParaMontar(long? estruturaId, int ordem) => new()
    {
        Posicao = Posicao, EstruturaId = estruturaId, Tipo = Tipo, Texto = Texto, Campos = Campos, Valores = Valores,
        Impressa = Impressa, Removida = Removida, Ordem = ordem,
    };
}

public sealed class EstruturaLaudoEdicao
{
    public long? Id { get; set; }
    public long? ExameEstruturaId { get; set; }
    /// <summary>Estrutura do catálogo (para "+ Palavra-chave").</summary>
    public long? EstruturaId { get; set; }
    public string Nome { get; set; } = "";
    public string? TituloImpresso { get; set; }
    public bool Impressa { get; set; } = true;
    /// <summary>Incluída só neste laudo (não está no modelo).</summary>
    public bool Adicional { get; set; }
    public bool Removida { get; set; }
    public List<LinhaLaudoEdicao> Linhas { get; set; } = [];

    /// <summary>Chave estável para a montagem (estruturas novas ainda sem id).</summary>
    public long Chave { get; } = Interlocked.Decrement(ref _seq);
    private static long _seq;
}

public sealed class LaudoEdicao
{
    public long Id { get; set; }
    public string Codigo { get; set; } = "";
    public int VersaoLinha { get; set; }
    public long AtendimentoExameId { get; set; }
    public long? ExameId { get; set; }
    public string Exame { get; set; } = "";
    public string Status { get; set; } = StatusLaudo.Rascunho;
    public long? ModeloId { get; set; }
    public bool UsaEstrutura { get; set; } = true;
    public string? Titulo { get; set; }
    /// <summary>Título da folha (fixo na tela): o do modelo; vazio ou incompleto, o nome do exame.</summary>
    public string TituloFixo => (Titulo ?? "").Trim() is { Length: > 0 } t && !t.Equals("ULTRASSONOGRAFIA", StringComparison.OrdinalIgnoreCase)
        ? t : "ULTRASSONOGRAFIA · " + Exame.Trim().ToUpperInvariant();
    public string? Tecnica { get; set; }
    public string? Rodape { get; set; }
    public string Conclusao { get; set; } = "";
    /// <summary>Modo "Texto livre": o laudo inteiro digitado.</summary>
    public string TextoLivre { get; set; } = "";
    public List<EstruturaLaudoEdicao> Estruturas { get; set; } = [];
    /// <summary>Considerações fora das estruturas (início, antes da conclusão, fim).</summary>
    public List<LinhaLaudoEdicao> Soltas { get; set; } = [];

    public bool Fechado => StatusLaudo.Fechado(Status);

    /// <summary>Laudo para montar a folha (prévia, "Espaço na folha", texto final e PDF).</summary>
    public LaudoParaMontar ParaMontar() => new()
    {
        Titulo = TituloFixo, Tecnica = Tecnica, Rodape = Rodape, Conclusao = Conclusao,
        Estruturas = Estruturas.Select((e, i) => new EstruturaParaMontar(e.Chave, e.Nome, e.TituloImpresso, e.Impressa, e.Removida, i)).ToList(),
        Linhas = [.. Estruturas.SelectMany(e => e.Linhas.Select((l, i) => l.ParaMontar(e.Chave, i))),
                  .. Soltas.Select((l, i) => l.ParaMontar(null, i))],
    };

    public LaudoMontado Montar() => MontadorLaudo.Montar(ParaMontar());

    /// <summary>Texto que vai para laudos.texto_final e laudo_versoes.</summary>
    public string TextoFinal() => UsaEstrutura ? Montar().TextoFinal() : TextoLivre.Trim();

    /// <summary>Campos ainda vazios (a tela avisa antes de marcar pronto).</summary>
    public int CamposVazios => !UsaEstrutura ? 0 : Estruturas.Where(e => e.Impressa && !e.Removida)
        .SelectMany(e => e.Linhas).Concat(Soltas).Where(l => l.Impressa && !l.Removida)
        .Sum(l => TextoLaudo.ContarVazios(l.Texto, l.Campos, l.Valores));

    /// <summary>Conclusões sugeridas pelas palavras-chave usadas (impressas) e que ainda não estão na conclusão.</summary>
    public IReadOnlyList<string> Sugestoes => Estruturas.Where(e => !e.Removida).SelectMany(e => e.Linhas)
        .Where(l => l.Impressa && !l.Removida && !string.IsNullOrWhiteSpace(l.ConclusaoSugerida))
        .Select(l => l.ConclusaoSugerida!.Trim()).Distinct()
        .Where(s => !Conclusao.Contains(s.TrimEnd('.'), StringComparison.OrdinalIgnoreCase)).ToList();
}

public sealed record ExameParaLaudar(long AtendimentoExameId, long? ExameId, string Exame, long? LaudoId, string? LaudoCodigo, string? Status);

public sealed record CabecalhoLaudo(long AtendimentoId, string AtendimentoCodigo, DateTime DataHora, long PacienteId, string PacienteCodigo,
                                    string PacienteNome, DateOnly? Nascimento, string Convenio, string? Solicitante, string StatusAtendimento)
{
    public string Idade => Nascimento is { } n ? $"{Pessoas.Idade(n, DateOnly.FromDateTime(DataHora))} anos" : "idade não informada";
}

public sealed record LaudoAnterior(long LaudoId, string LaudoCodigo, DateTime DataHora, string Exame, long? ExameId, string Texto);

/// <summary>Resultado de abrir um laudo: se outro computador está com ele aberto, a tela fica só de leitura.</summary>
public sealed record LaudoAberto(LaudoEdicao Laudo, string? TravadoPor);

public static class LaudoRepositorio
{
    // ------------------------------------------------------------------ leitura do atendimento

    public static async Task<CabecalhoLaudo?> CabecalhoAsync(BancoEconcenter banco, long atendimentoId, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT a.id, a.codigo, a.data_hora, p.id, p.codigo, p.nome, p.data_nascimento,
                   CASE a.forma_pagamento WHEN 'convenio' THEN coalesce(cv.nome, 'Convênio') WHEN 'cortesia' THEN 'Cortesia' ELSE 'Particular' END,
                   m.nome, a.status
              FROM econ.atendimentos a JOIN econ.pacientes p ON p.id = a.paciente_id
              LEFT JOIN econ.convenios cv ON cv.id = a.convenio_id
              LEFT JOIN econ.medicos m ON m.id = a.medico_solicitante_id
             WHERE a.id = @id
            """, ("id", atendimentoId));
        await using var r = await c.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return new(r.GetInt64(0), r.GetString(1), r.GetDateTime(2).ToLocalTime(), r.GetInt64(3), r.GetString(4), r.GetString(5),
                   r.IsDBNull(6) ? null : r.GetFieldValue<DateOnly>(6), r.GetString(7), r.Texto(8), r.GetString(9));
    }

    /// <summary>Os exames do atendimento (uma aba para cada), com o laudo de cada um se já existir.</summary>
    public static async Task<List<ExameParaLaudar>> ExamesAsync(BancoEconcenter banco, long atendimentoId, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT ae.id, ae.exame_id, coalesce(e.nome, ae.exame_avulso_nome), l.id, l.codigo, l.status
              FROM econ.atendimento_exames ae
              LEFT JOIN econ.exames e ON e.id = ae.exame_id
              LEFT JOIN econ.laudos l ON l.atendimento_exame_id = ae.id AND l.ativo
             WHERE ae.atendimento_id = @a AND ae.ativo
             ORDER BY coalesce(ae.ordem_laudo, ae.numero), ae.numero
            """, ("a", atendimentoId));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<ExameParaLaudar>();
        while (await r.ReadAsync(ct))
            l.Add(new(r.GetInt64(0), r.IsDBNull(1) ? null : r.GetInt64(1), r.GetString(2), r.IsDBNull(3) ? null : r.GetInt64(3), r.Texto(4), r.Texto(5)));
        return l;
    }

    // ------------------------------------------------------------------ abrir (cria do modelo padrão) e trava

    /// <summary>
    /// Abre o laudo do exame. Na primeira vez cria a partir do modelo padrão do exame (ou em branco, para avulso).
    /// Pega a trava "em edição" deste computador, a não ser que outro esteja editando (trava recente).
    /// </summary>
    public static async Task<LaudoAberto> AbrirAsync(BancoEconcenter banco, long atendimentoExameId, long? usuarioId, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        var minutos = int.TryParse((await ConfiguracoesRepositorio.ObterAsync(con, ct)).GetValueOrDefault("laudo.trava_minutos"), out var mm) ? mm : 30;

        var laudoId = await Sql.ScalarAsync<long?>(con, null,
            "SELECT id FROM econ.laudos WHERE atendimento_exame_id = @ae AND ativo", ct, ("ae", atendimentoExameId));
        if (laudoId is null)
        {
            await using var tx = await con.BeginTransactionAsync(ct);
            var exameId = await Sql.ScalarAsync<long?>(con, tx, "SELECT exame_id FROM econ.atendimento_exames WHERE id = @ae", ct, ("ae", atendimentoExameId));
            var modelo = exameId is null ? null : await Sql.ScalarAsync<long?>(con, tx,
                "SELECT id FROM econ.exame_modelos WHERE exame_id = @e AND ativo ORDER BY padrao DESC, ordem, id LIMIT 1", ct, ("e", exameId));
            laudoId = (await Sql.ScalarAsync<long?>(con, tx, """
                INSERT INTO econ.laudos (atendimento_exame_id, qtd_imagens_impressao, titulo)
                SELECT @ae, 0, 'ULTRASSONOGRAFIA ' || upper(coalesce(e.nome, ae.exame_avulso_nome))
                  FROM econ.atendimento_exames ae LEFT JOIN econ.exames e ON e.id = ae.exame_id WHERE ae.id = @ae
                RETURNING id
                """, ct, ("ae", atendimentoExameId)))!.Value;
            if (modelo is { } m) await CopiarModeloAsync(con, tx, laudoId.Value, m, ct);
            await tx.CommitAsync(ct);
        }

        // Trava "em edição": pega se estiver livre, vencida ou já for deste usuário neste computador
        string? travadoPor = null;
        await using (var c = Sql.Cmd(con, """
            UPDATE econ.laudos SET em_edicao_por = econ.usuario_atual(), em_edicao_estacao = econ.estacao_atual(), em_edicao_desde = now()
             WHERE id = @id AND (em_edicao_por IS NULL OR em_edicao_desde < now() - make_interval(mins => @min)
                                 OR (em_edicao_por IS NOT DISTINCT FROM econ.usuario_atual() AND em_edicao_estacao IS NOT DISTINCT FROM econ.estacao_atual()))
            RETURNING id
            """, ("id", laudoId.Value), ("min", minutos)))
            if (await c.ExecuteScalarAsync(ct) is null)
                travadoPor = await Sql.ScalarAsync<string>(con, null, """
                    SELECT coalesce(u.nome, 'outra pessoa') || ' em ' || coalesce(l.em_edicao_estacao, 'outro computador')
                      FROM econ.laudos l LEFT JOIN econ.usuarios u ON u.id = l.em_edicao_por WHERE l.id = @id
                    """, ct, ("id", laudoId.Value));

        return new((await LerAsync(con, laudoId.Value, ct))!, travadoPor);
    }

    /// <summary>Solta a trava (sair do laudo, fechar o programa).</summary>
    public static async Task LiberarAsync(BancoEconcenter banco, long laudoId, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await Sql.ExecAsync(con, null, """
            UPDATE econ.laudos SET em_edicao_por = NULL, em_edicao_estacao = NULL, em_edicao_desde = NULL
             WHERE id = @id AND em_edicao_estacao IS NOT DISTINCT FROM econ.estacao_atual()
            """, ct, ("id", laudoId));
    }

    private static async Task CopiarModeloAsync(NpgsqlConnection con, NpgsqlTransaction tx, long laudoId, long modeloId, CancellationToken ct)
    {
        await Sql.ExecAsync(con, tx, """
            UPDATE econ.laudos l SET modelo_id = m.id, titulo = coalesce(m.titulo_laudo, l.titulo), linha_tecnica = m.linha_tecnica,
                   rodape = m.rodape, impressao_diagnostica = m.conclusao_normal, usa_estrutura = true
              FROM econ.exame_modelos m WHERE m.id = @m AND l.id = @l
            """, ct, ("m", modeloId), ("l", laudoId));
        var ordemBase = await Sql.ScalarAsync<int>(con, tx, "SELECT coalesce(max(ordem), 0) FROM econ.laudo_estruturas WHERE laudo_id = @l", ct, ("l", laudoId));
        // Estruturas ativas do modelo (na ordem) e as linhas ativas de cada uma; opcional = impressa false
        await Sql.ExecAsync(con, tx, """
            WITH es AS (
                INSERT INTO econ.laudo_estruturas (laudo_id, exame_estrutura_id, nome, titulo_impresso, ordem)
                SELECT @l, s.id, coalesce(c.nome, s.nome), s.titulo_impresso, @base + row_number() OVER (ORDER BY s.ordem, s.id)
                  FROM econ.exame_estruturas s LEFT JOIN econ.estruturas c ON c.id = s.estrutura_id
                 WHERE s.modelo_id = @m AND s.ativo
                RETURNING id, exame_estrutura_id)
            INSERT INTO econ.laudo_linhas (laudo_id, laudo_estrutura_id, posicao, tipo, modelo_linha_id, frase_id, texto_modelo, campos, impressa, ordem)
            SELECT @l, es.id, 'estrutura', 'frase', ml.id, ml.frase_id, ml.texto, ml.campos, ml.impressa_padrao,
                   row_number() OVER (PARTITION BY es.id ORDER BY ml.ordem, ml.id)
              FROM es JOIN econ.modelo_linhas ml ON ml.exame_estrutura_id = es.exame_estrutura_id AND ml.ativo
            """, ct, ("l", laudoId), ("m", modeloId), ("base", ordemBase));
    }

    /// <summary>
    /// Troca o modelo de um laudo em andamento: o que havia fica marcado como removido (nada se apaga)
    /// e o novo modelo é copiado. Retorna o laudo relido.
    /// </summary>
    public static async Task<LaudoEdicao> TrocarModeloAsync(BancoEconcenter banco, LaudoEdicao laudo, long modeloId, CancellationToken ct = default)
    {
        if (laudo.Fechado) throw new RegraNegocioException("Reabra o laudo para trocar o modelo.");
        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        if (await Sql.ExecAsync(con, tx, "UPDATE econ.laudos SET atualizado_em = now() WHERE id = @id AND versao_linha = @v", ct,
                ("id", laudo.Id), ("v", laudo.VersaoLinha)) == 0)
            throw new ConflitoEdicaoException("laudos", laudo.Id);
        await Sql.ExecAsync(con, tx, "UPDATE econ.laudo_estruturas SET removida = true WHERE laudo_id = @l AND NOT removida", ct, ("l", laudo.Id));
        await Sql.ExecAsync(con, tx, "UPDATE econ.laudo_linhas SET removida = true WHERE laudo_id = @l AND NOT removida", ct, ("l", laudo.Id));
        await CopiarModeloAsync(con, tx, laudo.Id, modeloId, ct);
        await tx.CommitAsync(ct);
        return (await LerAsync(con, laudo.Id, ct))!;
    }

    public static async Task<LaudoEdicao?> LerAsync(BancoEconcenter banco, long laudoId, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        return await LerAsync(con, laudoId, ct);
    }

    /// <summary>Lê o laudo numa conexão já aberta (a Marina decide dentro da mesma transação).</summary>
    internal static async Task<LaudoEdicao?> LerAsync(NpgsqlConnection con, long laudoId, CancellationToken ct)
    {
        LaudoEdicao? l = null;
        await using (var c = Sql.Cmd(con, """
            SELECT l.id, l.codigo, l.versao_linha, l.atendimento_exame_id, ae.exame_id, coalesce(e.nome, ae.exame_avulso_nome), l.status,
                   l.modelo_id, l.usa_estrutura, l.titulo, l.linha_tecnica, l.rodape, coalesce(l.impressao_diagnostica, ''), coalesce(l.texto_final, '')
              FROM econ.laudos l JOIN econ.atendimento_exames ae ON ae.id = l.atendimento_exame_id
              LEFT JOIN econ.exames e ON e.id = ae.exame_id
             WHERE l.id = @id
            """, ("id", laudoId)))
        await using (var r = await c.ExecuteReaderAsync(ct))
            if (await r.ReadAsync(ct))
                l = new LaudoEdicao
                {
                    Id = r.GetInt64(0), Codigo = r.GetString(1), VersaoLinha = r.GetInt32(2), AtendimentoExameId = r.GetInt64(3),
                    ExameId = r.IsDBNull(4) ? null : r.GetInt64(4), Exame = r.GetString(5), Status = r.GetString(6),
                    ModeloId = r.IsDBNull(7) ? null : r.GetInt64(7), UsaEstrutura = r.GetBoolean(8), Titulo = r.Texto(9), Tecnica = r.Texto(10),
                    Rodape = r.Texto(11), Conclusao = r.GetString(12), TextoLivre = r.GetBoolean(8) ? "" : r.GetString(13),
                };
        if (l is null) return null;

        var estruturas = new Dictionary<long, EstruturaLaudoEdicao>();
        await using (var c = Sql.Cmd(con, """
            SELECT le.id, le.exame_estrutura_id, coalesce(xs.estrutura_id,
                       (SELECT c.id FROM econ.estruturas c WHERE c.ativo AND econ.sem_acento(c.nome) = econ.sem_acento(le.nome) LIMIT 1)),
                   le.nome, le.titulo_impresso, le.impressa, le.adicional
              FROM econ.laudo_estruturas le LEFT JOIN econ.exame_estruturas xs ON xs.id = le.exame_estrutura_id
             WHERE le.laudo_id = @l AND NOT le.removida
             ORDER BY le.ordem, le.id
            """, ("l", laudoId)))
        await using (var r = await c.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
            {
                var e = new EstruturaLaudoEdicao
                {
                    Id = r.GetInt64(0), ExameEstruturaId = r.IsDBNull(1) ? null : r.GetInt64(1), EstruturaId = r.IsDBNull(2) ? null : r.GetInt64(2),
                    Nome = r.GetString(3), TituloImpresso = r.Texto(4), Impressa = r.GetBoolean(5), Adicional = r.GetBoolean(6),
                };
                estruturas[e.Id!.Value] = e;
                l.Estruturas.Add(e);
            }

        await using (var c = Sql.Cmd(con, """
            SELECT ll.id, ll.laudo_estrutura_id, ll.posicao, ll.tipo, ll.modelo_linha_id, ll.frase_id, ll.texto_modelo, ll.campos::text,
                   ll.valores::text, ll.impressa, f.conclusao_sugerida
              FROM econ.laudo_linhas ll LEFT JOIN econ.estrutura_frases f ON f.id = ll.frase_id
             WHERE ll.laudo_id = @l AND NOT ll.removida
             ORDER BY ll.ordem, ll.id
            """, ("l", laudoId)))
        await using (var r = await c.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
            {
                var linha = new LinhaLaudoEdicao
                {
                    Id = r.GetInt64(0), Posicao = Posicao(r.GetString(2)), Tipo = Tipo(r.GetString(3)),
                    ModeloLinhaId = r.IsDBNull(4) ? null : r.GetInt64(4), FraseId = r.IsDBNull(5) ? null : r.GetInt64(5), Texto = r.GetString(6),
                    Campos = [.. CampoLaudo.LerLista(r.GetString(7))], Valores = LerValores(r.GetString(8)), Impressa = r.GetBoolean(9),
                    ConclusaoSugerida = r.Texto(10),
                };
                if (!r.IsDBNull(1) && estruturas.TryGetValue(r.GetInt64(1), out var e)) e.Linhas.Add(linha);
                else if (r.IsDBNull(1)) l.Soltas.Add(linha);
            }
        return l;
    }

    // ------------------------------------------------------------------ salvar ("Salvo automaticamente")

    /// <summary>Grava tudo numa transação (trava otimista no laudo). Retorna a nova versão.</summary>
    public static async Task<int> SalvarAsync(BancoEconcenter banco, LaudoEdicao l, CancellationToken ct = default)
    {
        if (l.Fechado) throw new RegraNegocioException("Este laudo está pronto. Reabra para corrigir.");
        Validar(l);
        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        var desfazer = FotoDosIds(l);
        try
        {
            var nova = await GravarAsync(con, tx, l, ct);
            await tx.CommitAsync(ct);
            return nova;
        }
        catch { desfazer(); throw; }
    }

    /// <summary>A gravação dá ids e versão antes do commit; se falhar, a tela volta ao que o banco realmente tem.</summary>
    private static Action FotoDosIds(LaudoEdicao l)
    {
        var versao = l.VersaoLinha;
        var estruturas = l.Estruturas.Where(e => e.Id is null).ToList();
        var linhas = l.Estruturas.SelectMany(e => e.Linhas).Concat(l.Soltas).Where(x => x.Id is null).ToList();
        return () =>
        {
            l.VersaoLinha = versao;
            estruturas.ForEach(e => e.Id = null);
            linhas.ForEach(x => x.Id = null);
        };
    }

    private static void Validar(LaudoEdicao l)
    {
        var digitadas = l.Estruturas.SelectMany(e => e.Linhas).Concat(l.Soltas).Where(x => x.Tipo != TipoLinha.Frase && !x.Removida);
        if (digitadas.Any(x => x.Texto.Length > TextoLaudo.LimiteCaracteres))
            throw new RegraNegocioException($"Uma consideração ou linha digitada passa de {TextoLaudo.LimiteCaracteres} caracteres. Encurte o texto.");
    }

    /// <summary>Grava o laudo editado (trava otimista no laudo). Usado também pela Marina ao confirmar uma sugestão.</summary>
    internal static async Task<int> GravarAsync(NpgsqlConnection con, NpgsqlTransaction tx, LaudoEdicao l, CancellationToken ct)
    {
        var nova = await Sql.ScalarAsync<int?>(con, tx, """
            UPDATE econ.laudos SET usa_estrutura = @u, titulo = @t, linha_tecnica = @tec, rodape = @rod, impressao_diagnostica = @c,
                   texto_final = CASE WHEN @u THEN texto_final ELSE @livre END, em_edicao_desde = now()
             WHERE id = @id AND versao_linha = @v RETURNING versao_linha
            """, ct, ("u", l.UsaEstrutura), ("t", Sql.Nulo(l.Titulo)), ("tec", Sql.Nulo(l.Tecnica)), ("rod", Sql.Nulo(l.Rodape)),
            ("c", l.Conclusao), ("livre", l.TextoLivre), ("id", l.Id), ("v", l.VersaoLinha)) ?? throw new ConflitoEdicaoException("laudos", l.Id);

        var ordemE = 0;
        foreach (var e in l.Estruturas)
        {
            ordemE++;
            if (e.Id is null)
                e.Id = (await Sql.ScalarAsync<long?>(con, tx, """
                    INSERT INTO econ.laudo_estruturas (laudo_id, exame_estrutura_id, nome, titulo_impresso, impressa, adicional, removida, ordem)
                    VALUES (@l, @xs, @n, @t, @i, @a, @r, @o) RETURNING id
                    """, ct, ("l", l.Id), ("xs", e.ExameEstruturaId), ("n", e.Nome), ("t", Sql.Nulo(e.TituloImpresso)), ("i", e.Impressa),
                    ("a", e.Adicional), ("r", e.Removida), ("o", ordemE)))!.Value;
            else
                await Sql.ExecAsync(con, tx, """
                    UPDATE econ.laudo_estruturas SET titulo_impresso = @t, impressa = @i, removida = @r, ordem = @o WHERE id = @id AND laudo_id = @l
                    """, ct, ("t", Sql.Nulo(e.TituloImpresso)), ("i", e.Impressa), ("r", e.Removida), ("o", ordemE), ("id", e.Id.Value), ("l", l.Id));
            var o = 0;
            foreach (var x in e.Linhas) await GravarLinhaAsync(con, tx, l.Id, e.Id, x, ++o, ct);
        }
        var os = 0;
        foreach (var x in l.Soltas) await GravarLinhaAsync(con, tx, l.Id, null, x, ++os, ct);
        l.VersaoLinha = nova;
        return nova;
    }

    private static async Task GravarLinhaAsync(NpgsqlConnection con, NpgsqlTransaction tx, long laudoId, long? estruturaId, LinhaLaudoEdicao x, int ordem,
                                               CancellationToken ct)
    {
        var texto = x.Texto;
        var final = x.Removida ? "" : x.ParaMontar(estruturaId, ordem).TextoFinal();
        (string, object?)[] p =
        [
            ("t", texto), ("c", ExamesRepositorio.Json(CampoLaudo.EscreverLista(TextoLaudo.CamposUsados(texto, x.Campos)))),
            ("val", new NpgsqlParameter { Value = System.Text.Json.JsonSerializer.Serialize(x.Valores.Where(v => !string.IsNullOrWhiteSpace(v.Value))
                                                                                               .ToDictionary(v => v.Key, v => v.Value!.Trim())),
                                          NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Jsonb }),
            ("f", final), ("i", x.Impressa), ("r", x.Removida), ("o", ordem),
        ];
        if (x.Id is null)
            x.Id = (await Sql.ScalarAsync<long?>(con, tx, """
                INSERT INTO econ.laudo_linhas (laudo_id, laudo_estrutura_id, posicao, tipo, modelo_linha_id, frase_id, texto_modelo, campos, valores,
                                               texto_final, impressa, removida, ordem)
                VALUES (@l, @e, @pos, @tipo, @ml, @fr, @t, @c, @val, @f, @i, @r, @o) RETURNING id
                """, ct, [.. p, ("l", laudoId), ("e", estruturaId), ("pos", Posicao(x.Posicao)), ("tipo", Tipo(x.Tipo)), ("ml", x.ModeloLinhaId),
                          ("fr", x.FraseId)]))!.Value;
        else
            await Sql.ExecAsync(con, tx, """
                UPDATE econ.laudo_linhas SET texto_modelo = @t, campos = @c, valores = @val, texto_final = @f, impressa = @i, removida = @r, ordem = @o
                 WHERE id = @id AND laudo_id = @l
                """, ct, [.. p, ("id", x.Id.Value), ("l", laudoId)]);
    }

    // ------------------------------------------------------------------ pronto · reabrir · médica · assinar

    /// <summary>
    /// "Laudo pronto": grava, guarda o texto final em laudos.texto_final e numa versão imutável (laudo_versoes).
    /// O gatilho do banco passa o atendimento para Laudo.
    /// </summary>
    public static async Task<int> MarcarProntoAsync(BancoEconcenter banco, LaudoEdicao l, CancellationToken ct = default)
    {
        if (l.Fechado) throw new RegraNegocioException("Este laudo já está pronto.");
        Validar(l);
        var texto = l.TextoFinal();
        if (texto.Length == 0) throw new RegraNegocioException("O laudo está vazio.");
        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        await GravarAsync(con, tx, l, ct);
        await Sql.ExecAsync(con, tx, "UPDATE econ.laudos SET texto_final = @t WHERE id = @id", ct, ("t", texto), ("id", l.Id));
        var nova = await MudarSituacaoAsync(con, tx, l.Id, StatusLaudo.Pronto, null, null, ct) ?? throw new ConflitoEdicaoException("laudos", l.Id);
        await Sql.ExecAsync(con, tx, "INSERT INTO econ.laudo_versoes (laudo_id, versao, motivo, texto_final) VALUES (@l, 0, 'pronto', @t)", ct,
            ("l", l.Id), ("t", texto));
        await tx.CommitAsync(ct);
        (l.Status, l.VersaoLinha) = (StatusLaudo.Pronto, nova);
        return nova;
    }

    /// <summary>"Reabrir para corrigir": pronto ou com a médica voltam a ser rascunho. Assinado só com ld_retificar (retificação).</summary>
    public static async Task<int> ReabrirAsync(BancoEconcenter banco, LaudoEdicao l, bool podeRetificar, string motivo, CancellationToken ct = default)
    {
        CicloLaudo.Exigir(l.Status, StatusLaudo.Rascunho, podeRetificar);
        if (string.IsNullOrWhiteSpace(motivo) || motivo.Trim().Length < 5)
            throw new RegraNegocioException("Para reabrir o laudo, escreva o motivo.");
        var retificando = CicloLaudo.EhRetificacao(l.Status, StatusLaudo.Rascunho);
        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        var nova = await MudarSituacaoAsync(con, tx, l.Id, StatusLaudo.Rascunho, motivo.Trim(), l.VersaoLinha, ct)
                   ?? throw new ConflitoEdicaoException("laudos", l.Id);
        // Retificação: o texto assinado continua em laudo_versoes; o atendimento volta de Finalizou para Laudo
        // (volta para a fila) e só finaliza de novo quando todos estiverem assinados outra vez.
        if (retificando)
            await Sql.ExecAsync(con, tx, """
                UPDATE econ.atendimentos a SET status = 'laudo'
                  FROM econ.atendimento_exames ae
                 WHERE ae.id = @ae AND a.id = ae.atendimento_id AND a.status = 'finalizado'
                """, ct, ("ae", l.AtendimentoExameId));
        await tx.CommitAsync(ct);
        (l.Status, l.VersaoLinha) = (StatusLaudo.Rascunho, nova);
        return nova;
    }

    /// <summary>Atendimento de um exame (Paciente › laudo guardado › "Abrir em Laudos").</summary>
    public static async Task<long?> AtendimentoDoExameAsync(BancoEconcenter banco, long atendimentoExameId, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        return await Sql.ScalarAsync<long?>(con, null, "SELECT atendimento_id FROM econ.atendimento_exames WHERE id = @id", ct, ("id", atendimentoExameId));
    }

    /// <summary>"Enviar para a médica assinar": todos os laudos do atendimento precisam estar prontos.</summary>
    public static async Task EnviarParaMedicaAsync(BancoEconcenter banco, long atendimentoId, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        var faltam = await Sql.ScalarAsync<long>(con, null, """
            SELECT count(*) FROM econ.atendimento_exames ae
             WHERE ae.atendimento_id = @a AND ae.ativo
               AND NOT EXISTS (SELECT 1 FROM econ.laudos l WHERE l.atendimento_exame_id = ae.id AND l.ativo AND l.status <> 'rascunho')
            """, ct, ("a", atendimentoId));
        if (faltam > 0) throw new RegraNegocioException(faltam == 1 ? "Falta 1 laudo ficar pronto." : $"Faltam {faltam} laudos ficarem prontos.");
        await using var tx = await con.BeginTransactionAsync(ct);
        foreach (var id in await IdsAsync(con, tx, """
            SELECT l.id FROM econ.laudos l JOIN econ.atendimento_exames ae ON ae.id = l.atendimento_exame_id
             WHERE ae.atendimento_id = @a AND l.ativo AND l.status = 'pronto' ORDER BY l.id
            """, atendimentoId, ct))
            await MudarSituacaoAsync(con, tx, id, StatusLaudo.ComMedica, null, null, ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>
    /// "Assinar e finalizar (médica)": assinatura manual (o laudo impresso é assinado à mão; ICP-Brasil entra na Fase 6).
    /// Guarda a versão "assinado". O gatilho passa o atendimento para Finalizou quando todos estiverem assinados.
    /// </summary>
    public static async Task AssinarAsync(BancoEconcenter banco, long atendimentoId, CancellationToken ct = default, string tipoAssinatura = "manual")
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        var ids = new List<(long Id, string Texto)>();
        await using (var c = Sql.Cmd(con, tx, """
            SELECT l.id, coalesce(l.texto_final, '') FROM econ.laudos l JOIN econ.atendimento_exames ae ON ae.id = l.atendimento_exame_id
             WHERE ae.atendimento_id = @a AND ae.ativo AND l.ativo AND l.status IN ('pronto', 'com_medica') FOR UPDATE OF l
            """, ("a", atendimentoId)))
        await using (var r = await c.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) ids.Add((r.GetInt64(0), r.GetString(1)));
        if (ids.Count == 0) throw new RegraNegocioException("Não há laudo pronto para assinar neste atendimento.");
        foreach (var (id, texto) in ids)
        {
            await Sql.ExecAsync(con, tx, "UPDATE econ.laudos SET tipo_assinatura = @tipo WHERE id = @id", ct, ("id", id), ("tipo", tipoAssinatura));
            await MudarSituacaoAsync(con, tx, id, StatusLaudo.Assinado, null, null, ct);
            await Sql.ExecAsync(con, tx, "INSERT INTO econ.laudo_versoes (laudo_id, versao, motivo, texto_final) VALUES (@l, 0, 'assinado', @t)", ct,
                ("l", id), ("t", texto));
        }
        await tx.CommitAsync(ct);
    }

    /// <summary>
    /// Única forma de mudar a situação do laudo (V015): a função do banco confere a mudança, a permissão do usuário da sessão
    /// e o motivo, trava a linha e registra em laudo_transicoes. Devolve a nova versão, ou null se <paramref name="versao"/> não bate.
    /// </summary>
    public static async Task<int?> MudarSituacaoAsync(NpgsqlConnection con, NpgsqlTransaction? tx, long laudoId, string para,
                                                      string? motivo, int? versao, CancellationToken ct = default)
    {
        try
        {
            return await Sql.ScalarAsync<int?>(con, tx, "SELECT econ.laudo_mudar_situacao(@l, @p, @m, @v)", ct,
                ("l", laudoId), ("p", para), ("m", (object?)motivo ?? DBNull.Value), ("v", (object?)versao ?? DBNull.Value));
        }
        catch (PostgresException ex) when (ex.Hint?.StartsWith("ECON-LAU", StringComparison.Ordinal) == true)
        {
            throw new RegraNegocioException(ex.MessageText);
        }
    }

    private static async Task<List<long>> IdsAsync(NpgsqlConnection con, NpgsqlTransaction tx, string sql, long atendimentoId, CancellationToken ct)
    {
        var ids = new List<long>();
        await using var c = Sql.Cmd(con, tx, sql, ("a", atendimentoId));
        await using var r = await c.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) ids.Add(r.GetInt64(0));
        return ids;
    }

    // ------------------------------------------------------------------ comparar com anteriores

    public static async Task<List<LaudoAnterior>> AnterioresAsync(BancoEconcenter banco, long pacienteId, long? excetoLaudoId, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT laudo_id, laudo_codigo, data_hora, exame, exame_id, texto_final FROM econ.vw_laudos_anteriores
             WHERE paciente_id = @p AND (@x::bigint IS NULL OR laudo_id <> @x::bigint) ORDER BY data_hora DESC
            """, ("p", pacienteId), ("x", excetoLaudoId));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<LaudoAnterior>();
        while (await r.ReadAsync(ct))
            l.Add(new(r.GetInt64(0), r.GetString(1), r.GetDateTime(2).ToLocalTime(), r.GetString(3), r.IsDBNull(4) ? null : r.GetInt64(4), r.GetString(5)));
        return l;
    }

    // ------------------------------------------------------------------ conversões

    public static PosicaoLinha Posicao(string s) => s switch
    {
        "inicio" => PosicaoLinha.Inicio,
        "antes_conclusao" => PosicaoLinha.AntesConclusao,
        "conclusao" => PosicaoLinha.Conclusao,
        "fim" => PosicaoLinha.Fim,
        _ => PosicaoLinha.Estrutura,
    };

    public static string Posicao(PosicaoLinha p) => p switch
    {
        PosicaoLinha.Inicio => "inicio",
        PosicaoLinha.AntesConclusao => "antes_conclusao",
        PosicaoLinha.Conclusao => "conclusao",
        PosicaoLinha.Fim => "fim",
        _ => "estrutura",
    };

    public static TipoLinha Tipo(string s) => s switch { "manual" => TipoLinha.Manual, "consideracao" => TipoLinha.Consideracao, _ => TipoLinha.Frase };
    public static string Tipo(TipoLinha t) => t switch { TipoLinha.Manual => "manual", TipoLinha.Consideracao => "consideracao", _ => "frase" };

    private static Dictionary<string, string?> LerValores(string json)
    {
        try { return System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string?>>(json) ?? []; }
        catch (System.Text.Json.JsonException) { return []; }
    }
}
