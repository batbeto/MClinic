using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Econcenter.Core.Dominio;
using Econcenter.Dados.WhatsApp;
using Npgsql;

namespace Econcenter.Dados.Repositorios;

public sealed record ModeloMensagem(long Id, string Codigo, string Nome, string Texto, string? Automatico, IReadOnlyList<CampoMensagem> Campos,
                                    string? ModeloMeta, int Ordem, bool Ativo, int VersaoLinha)
{
    /// <summary>Campos {cN} do texto com o rótulo cadastrado (ou "Campo N").</summary>
    public List<CampoMensagem> CamposDoTexto => TextoMensagem.CamposComRotulo(Texto, Campos);
}

public sealed class ModeloMensagemEdicao
{
    public long? Id { get; set; }
    public int VersaoLinha { get; set; }
    public string Nome { get; set; } = "";
    public string Texto { get; set; } = "";
    public string? Automatico { get; set; }
    public string? ModeloMeta { get; set; }
    /// <summary>Rótulo de cada {cN} (chave → rótulo).</summary>
    public Dictionary<string, string> Rotulos { get; set; } = [];
}

public sealed record Conversa(string Telefone, DateTime UltimaEm, string? UltimaTexto, string UltimaDirecao, int NaoLidas, long? PacienteId,
                              string? PacienteNome, string? PacienteCodigo, string? NomeContato, bool PediuRemarcar, bool ComFalha)
{
    public string Nome => PacienteNome ?? NomeContato ?? Core.Dominio.WhatsApp.Mostrar(Telefone);
}

public sealed record MensagemConversa(long Id, string Direcao, string Tipo, string Conteudo, string Status, string? Erro, DateTime CriadoEm,
                                      string? ArquivoNome, string? Modelo, string? Autor, string? Resposta)
{
    public bool Entrada => Direcao == "entrada";
}

/// <summary>Mensagem reservada para envio (fila).</summary>
public sealed record MensagemFila(long Id, string Telefone, string Tipo, string Conteudo, long? AtendimentoId, long? PacienteId, long? ModeloId, string? ArquivoNome);

/// <summary>O que chegou pela nuvem (webhook do provedor).</summary>
public sealed record EventoRecebido(long Seq, string Tipo, string? IdExterno, string? Telefone, string? Texto, string? Nome, DateTime? Em, string? Status);

/// <summary>Configuração do WhatsApp + envios automáticos ligados.</summary>
public sealed record ConfigAutomaticas(IReadOnlyDictionary<string, bool> Ligadas, TimeOnly HoraLembrete, DateTime? Desde);

/// <summary>WhatsApp: configuração, mensagens padronizadas, conversas, fila de envio, automáticas e respostas.</summary>
public static class WhatsAppRepositorio
{
    public const string Tipo = "whatsapp";
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    // =================================================================== configuração

    public static async Task<(ConfigWhatsApp Config, ConfigAutomaticas Auto, Integracao Linha)> ConfigAsync(BancoEconcenter banco, CancellationToken ct = default)
    {
        var i = await IntegracoesRepositorio.LerAsync(banco, Tipo, ct);
        var c = new ConfigWhatsApp
        {
            Provedor = i.Provedor is { Length: > 0 } p ? p : Core.Dominio.WhatsApp.Uazapi, Habilitado = i.Habilitada,
            NumeroClinica = i.Texto("numero"), Url = i.Texto("url"), Instancia = i.Texto("instancia"), InstanceId = i.Texto("instance_id"),
            PhoneNumberId = i.Texto("phone_number_id"), WabaId = i.Texto("waba_id"), VerifyToken = i.Texto("verify_token"),
            Token = i.Segredo("token"), AdminToken = i.Segredo("admin_token"), ClientToken = i.Segredo("client_token"), AppSecret = i.Segredo("app_secret"),
        };
        var ligadas = MensagemAutomatica.Todas.ToDictionary(t => t.Valor, t => i.Config["auto"]?[t.Valor]?.GetValue<bool>() ?? false);
        var hora = TimeOnly.TryParse(i.Texto("hora_lembrete"), PtBr, out var h) ? h : new TimeOnly(8, 0);
        DateTime? desde = DateTime.TryParse(i.Texto("auto_desde"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d) ? d : null;
        return (c, new ConfigAutomaticas(ligadas, hora, desde), i);
    }

    /// <summary>Salva. Tokens em branco mantêm os guardados. Ligar uma automática marca "a partir de agora" (não manda para o passado).</summary>
    public static async Task SalvarConfigAsync(BancoEconcenter banco, Integracao atual, ConfigWhatsApp c, IReadOnlyDictionary<string, bool> ligadas,
                                               TimeOnly horaLembrete, CancellationToken ct = default)
    {
        if (c.NumeroClinica is { Length: > 0 } n && Core.Dominio.WhatsApp.Numero(n) is null) throw new RegraNegocioException("Confira o número da clínica (com DDD).");
        if (c.Url is { Length: > 0 } u && !Uri.TryCreate(u.Trim(), UriKind.Absolute, out _)) throw new RegraNegocioException("A URL do servidor precisa começar com https://");
        var config = new JsonObject
        {
            ["numero"] = c.NumeroClinica?.Trim(), ["url"] = c.Url?.Trim(), ["instancia"] = c.Instancia?.Trim(), ["instance_id"] = c.InstanceId?.Trim(),
            ["phone_number_id"] = c.PhoneNumberId?.Trim(), ["waba_id"] = c.WabaId?.Trim(), ["verify_token"] = c.VerifyToken?.Trim(),
            ["hora_lembrete"] = horaLembrete.ToString("HH:mm", CultureInfo.InvariantCulture),
            ["auto"] = new JsonObject(ligadas.Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)kv.Value))),
            ["auto_desde"] = atual.Texto("auto_desde") ?? DateTime.UtcNow.ToString("O"),
        };
        // Se nada estava ligado antes e agora liga, começa a valer agora
        if (!MensagemAutomatica.Todas.Any(t => atual.Config["auto"]?[t.Valor]?.GetValue<bool>() == true) && ligadas.Values.Any(v => v))
            config["auto_desde"] = DateTime.UtcNow.ToString("O");
        var segredos = new Dictionary<string, string?>
        {
            ["token"] = c.Token, ["admin_token"] = c.AdminToken, ["client_token"] = c.ClientToken, ["app_secret"] = c.AppSecret,
        };
        await IntegracoesRepositorio.SalvarAsync(banco, atual, c.Provedor, config, segredos, c.Habilitado, ct);
    }

    // =================================================================== mensagens padronizadas

    public static async Task<List<ModeloMensagem>> ModelosAsync(BancoEconcenter banco, bool incluirDesativados = false, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT id, codigo, nome, texto, automatico, campos::text, modelo_meta, ordem, ativo, versao_linha
              FROM econ.modelos_mensagem WHERE @todos OR ativo ORDER BY ativo DESC, automatico IS NULL, ordem, nome
            """, ("todos", incluirDesativados));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<ModeloMensagem>();
        while (await r.ReadAsync(ct))
            l.Add(new(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.Texto(4), LerCampos(r.GetString(5)), r.Texto(6), r.GetInt32(7),
                      r.GetBoolean(8), r.GetInt32(9)));
        return l;
    }

    private static List<CampoMensagem> LerCampos(string json) =>
        (JsonNode.Parse(json) as JsonArray ?? []).Select(n => new CampoMensagem(n?["chave"]?.GetValue<string>() ?? "", n?["rotulo"]?.GetValue<string>() ?? ""))
                                                 .Where(x => x.Chave.Length > 0).ToList();

    public static ModeloMensagemEdicao ParaEdicao(ModeloMensagem m) => new()
    {
        Id = m.Id, VersaoLinha = m.VersaoLinha, Nome = m.Nome, Texto = m.Texto, Automatico = m.Automatico, ModeloMeta = m.ModeloMeta,
        Rotulos = m.Campos.ToDictionary(c => c.Chave, c => c.Rotulo),
    };

    public static async Task<long> SalvarModeloAsync(BancoEconcenter banco, ModeloMensagemEdicao e, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(e.Nome)) throw new RegraNegocioException("Dê um nome para a mensagem (ex.: Valor do exame).");
        if (string.IsNullOrWhiteSpace(e.Texto)) throw new RegraNegocioException("Escreva o texto da mensagem.");
        if (e.Texto.Length > 2000) throw new RegraNegocioException("A mensagem pode ter até 2.000 caracteres.");
        if (TextoMensagem.Desconhecidas(e.Texto) is { Count: > 0 } d)
            throw new RegraNegocioException($"Não conheço {string.Join(", ", d.Select(x => "{" + x + "}"))}. Use {{c1}}, {{c2}}… ou uma das variáveis da lista.");
        if (e.Automatico is { Length: > 0 } a && MensagemAutomatica.Todas.All(t => t.Valor != a)) throw new RegraNegocioException("Envio automático inválido.");
        var campos = new JsonArray(TextoMensagem.Campos(e.Texto).Select(c => (JsonNode)new JsonObject
        {
            ["chave"] = c, ["rotulo"] = e.Rotulos.TryGetValue(c, out var r) && !string.IsNullOrWhiteSpace(r) ? r.Trim() : $"Campo {c[1..]}",
        }).ToArray());
        (string, object?)[] p =
        [
            ("n", e.Nome.Trim()), ("t", e.Texto.Trim()), ("a", string.IsNullOrWhiteSpace(e.Automatico) ? null : e.Automatico),
            ("c", ExamesRepositorio.Json(campos.ToJsonString())), ("m", Sql.Nulo(e.ModeloMeta)),
        ];
        await using var con = await banco.AbrirAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);
        try
        {
            // Um modelo por envio automático: o anterior deixa de ser automático (continua como manual)
            if (p[2].Item2 is string auto)
                await Sql.ExecAsync(con, tx, "UPDATE econ.modelos_mensagem SET automatico = NULL WHERE automatico = @a AND ativo AND (@id::bigint IS NULL OR id <> @id::bigint)", ct,
                    ("a", auto), ("id", e.Id));
            long id;
            if (e.Id is null)
                id = (await Sql.ScalarAsync<long?>(con, tx, """
                    INSERT INTO econ.modelos_mensagem (nome, texto, automatico, campos, modelo_meta, ordem)
                    VALUES (@n, @t, @a, @c, @m, (SELECT coalesce(max(ordem), 0) + 1 FROM econ.modelos_mensagem)) RETURNING id
                    """, ct, p))!.Value;
            else
            {
                if (await Sql.ExecAsync(con, tx, """
                        UPDATE econ.modelos_mensagem SET nome = @n, texto = @t, automatico = @a, campos = @c, modelo_meta = @m
                         WHERE id = @id AND versao_linha = @v
                        """, ct, [.. p, ("id", e.Id.Value), ("v", e.VersaoLinha)]) == 0)
                    throw new ConflitoEdicaoException("modelos_mensagem", e.Id.Value);
                id = e.Id.Value;
            }
            await tx.CommitAsync(ct);
            return id;
        }
        catch (PostgresException ex) when (Sql.EhUnico(ex))
        {
            throw new RegraNegocioException($"Já existe uma mensagem chamada \"{e.Nome.Trim()}\".");
        }
    }

    public static async Task<int> AlternarModeloAsync(BancoEconcenter banco, long id, int versao, bool ativo, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        return await Sql.ScalarAsync<int?>(con, null,
            "UPDATE econ.modelos_mensagem SET ativo = @a, automatico = CASE WHEN @a THEN automatico END WHERE id = @id AND versao_linha = @v RETURNING versao_linha",
            ct, ("a", ativo), ("id", id), ("v", versao)) ?? throw new ConflitoEdicaoException("modelos_mensagem", id);
    }

    // =================================================================== conversas

    public static async Task<List<Conversa>> ConversasAsync(BancoEconcenter banco, string? busca, CancellationToken ct = default)
    {
        var q = (busca ?? "").Trim();
        var digitos = new string(q.Where(char.IsDigit).ToArray());
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT v.telefone, v.ultima_em, v.ultima_texto, v.ultima_direcao, v.nao_lidas::int, p.id, p.nome, p.codigo, v.nome_contato,
                   coalesce(v.pediu_remarcar, false), coalesce(v.com_falha, false)
              FROM econ.vw_conversas v
              LEFT JOIN econ.pacientes p ON p.id = v.paciente_id
             WHERE @q = '' OR econ.sem_acento(coalesce(p.nome, '') || ' ' || coalesce(v.nome_contato, '')) ILIKE '%' || econ.sem_acento(@q) || '%'
                OR (length(@d) >= 4 AND v.telefone LIKE '%' || @d || '%')
             ORDER BY v.nao_lidas > 0 DESC, v.ultima_em DESC
             LIMIT 200
            """, ("q", q), ("d", digitos));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<Conversa>();
        while (await r.ReadAsync(ct))
            l.Add(new(r.GetString(0), r.GetDateTime(1).ToLocalTime(), r.Texto(2), r.GetString(3), r.GetInt32(4), r.IsDBNull(5) ? null : r.GetInt64(5),
                      r.Texto(6), r.Texto(7), r.Texto(8), r.GetBoolean(9), r.GetBoolean(10)));
        return l;
    }

    public static async Task<List<MensagemConversa>> MensagensAsync(BancoEconcenter banco, string telefone, int limite = 300, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT * FROM (
                SELECT m.id, m.direcao, m.tipo, m.conteudo, m.status, m.erro, m.criado_em, m.arquivo_nome, mo.nome, u.nome, m.resposta
                  FROM econ.mensagens m
                  LEFT JOIN econ.modelos_mensagem mo ON mo.id = m.modelo_id
                  LEFT JOIN econ.usuarios u ON u.id = m.criado_por
                 WHERE m.telefone = @t
                 ORDER BY m.criado_em DESC, m.id DESC LIMIT @lim) x
             ORDER BY x.criado_em, x.id
            """, ("t", telefone), ("lim", limite));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<MensagemConversa>();
        while (await r.ReadAsync(ct))
            l.Add(new(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.Texto(5), r.GetDateTime(6).ToLocalTime(),
                      r.Texto(7), r.Texto(8), r.Texto(9), r.Texto(10)));
        return l;
    }

    public static async Task MarcarLidasAsync(BancoEconcenter banco, string telefone, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await Sql.ExecAsync(con, null, "UPDATE econ.mensagens SET lida_em = now() WHERE telefone = @t AND direcao = 'entrada' AND lida_em IS NULL", ct, ("t", telefone));
    }

    /// <summary>Paciente dono do número (pelos 8 últimos dígitos, que não mudam com o 9 da frente).</summary>
    public static async Task<(long Id, string Nome, string Codigo)?> PacienteDoTelefoneAsync(BancoEconcenter banco, string numero, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        return await PacienteDoTelefone(con, null, numero, ct);
    }

    private static async Task<(long, string, string)?> PacienteDoTelefone(NpgsqlConnection con, NpgsqlTransaction? tx, string numero, CancellationToken ct)
    {
        if (numero.Length < 8) return null;
        await using var c = Sql.Cmd(con, tx, """
            SELECT id, nome, codigo FROM econ.pacientes
             WHERE ativo AND right(econ.so_digitos(telefone), 8) = right(@n, 8)
             ORDER BY (SELECT max(a.data_hora) FROM econ.atendimentos a WHERE a.paciente_id = pacientes.id) DESC NULLS LAST, id DESC
             LIMIT 1
            """, ("n", numero));
        await using var r = await c.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? (r.GetInt64(0), r.GetString(1), r.GetString(2)) : null;
    }

    /// <summary>Pacientes com telefone, para "Nova conversa".</summary>
    public static async Task<List<(long Id, string Nome, string Codigo, string Telefone)>> BuscarPacientesAsync(BancoEconcenter banco, string busca, CancellationToken ct = default)
    {
        var q = busca.Trim();
        if (q.Length < 2) return [];
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT id, nome, codigo, telefone FROM econ.pacientes
             WHERE ativo AND telefone IS NOT NULL AND whatsapp
               AND (econ.sem_acento(nome) ILIKE '%' || econ.sem_acento(@q) || '%' OR codigo ILIKE '%' || @q || '%'
                    OR (length(econ.so_digitos(@q)) >= 4 AND econ.so_digitos(telefone) LIKE '%' || econ.so_digitos(@q) || '%'))
             ORDER BY econ.sem_acento(nome) LIMIT 15
            """, ("q", q));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<(long, string, string, string)>();
        while (await r.ReadAsync(ct)) l.Add((r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3)));
        return l;
    }

    // =================================================================== variáveis

    /// <summary>
    /// Valores das variáveis automáticas: dados da clínica e, se houver, do atendimento (o informado ou o próximo do paciente;
    /// sem próximo, o último).
    /// </summary>
    public static async Task<Dictionary<string, string?>> VariaveisAsync(BancoEconcenter banco, long? pacienteId, long? atendimentoId, CancellationToken ct = default)
    {
        var (clinica, _) = await ClinicaRepositorio.ObterAsync(banco, ct);
        var v = new Dictionary<string, string?>
        {
            ["clinica"] = clinica.Nome, ["endereco"] = string.IsNullOrWhiteSpace(clinica.Endereco) ? null : clinica.Endereco,
            ["telefone_clinica"] = clinica.Whatsapp ?? clinica.Telefone,
        };
        if (pacienteId is null && atendimentoId is null) return v;
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Sql.Cmd(con, """
            SELECT p.nome, a.id, a.codigo, a.data_hora,
                   (SELECT string_agg(coalesce(e.nome, ae.exame_avulso_nome), ', ' ORDER BY ae.numero)
                      FROM econ.atendimento_exames ae LEFT JOIN econ.exames e ON e.id = ae.exame_id WHERE ae.atendimento_id = a.id AND ae.ativo),
                   (SELECT string_agg(DISTINCT btrim(e.preparo), ' ')
                      FROM econ.atendimento_exames ae JOIN econ.exames e ON e.id = ae.exame_id
                     WHERE ae.atendimento_id = a.id AND ae.ativo AND coalesce(btrim(e.preparo), '') <> '')
              FROM econ.pacientes p
              LEFT JOIN LATERAL (
                    SELECT * FROM econ.atendimentos a
                     WHERE a.ativo AND a.paciente_id = p.id AND (@at::bigint IS NULL OR a.id = @at::bigint) AND a.status NOT IN ('cancelado')
                     ORDER BY (a.data_hora >= date_trunc('day', now())) DESC,
                              CASE WHEN a.data_hora >= date_trunc('day', now()) THEN a.data_hora END ASC,
                              a.data_hora DESC
                     LIMIT 1) a ON true
             WHERE p.id = coalesce(@p::bigint, (SELECT paciente_id FROM econ.atendimentos WHERE id = @at::bigint))
            """, ("p", pacienteId), ("at", atendimentoId));
        await using var r = await c.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return v;
        var nome = r.GetString(0);
        v["nome_completo"] = nome;
        v["paciente"] = nome.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() is { } pn
            ? CultureInfo.GetCultureInfo("pt-BR").TextInfo.ToTitleCase(pn.ToLowerInvariant()) : nome;
        if (!r.IsDBNull(1))
        {
            var quando = r.GetDateTime(3).ToLocalTime();
            v["atendimento"] = r.GetString(2);
            v["data"] = quando.ToString("dd/MM/yyyy", PtBr);
            v["dia_semana"] = quando.ToString("dddd", PtBr);
            v["hora"] = quando.ToString("HH:mm", PtBr);
            v["exames"] = r.Texto(4);
            v["preparo"] = r.Texto(5) ?? "não precisa de preparo especial.";
        }
        return v;
    }

    // =================================================================== envio

    /// <summary>Põe uma mensagem na fila (o Mensageiro envia em seguida). Retorna o id.</summary>
    public static async Task<long> EnfileirarAsync(BancoEconcenter banco, string numero, string texto, string tipo, long? pacienteId, long? atendimentoId,
                                                   long? modeloId, string? arquivoNome = null, CancellationToken ct = default)
    {
        if (Core.Dominio.WhatsApp.Numero(numero) is not { } n) throw new RegraNegocioException("Número de WhatsApp inválido. Use DDD + número.");
        if (string.IsNullOrWhiteSpace(texto) && arquivoNome is null) throw new RegraNegocioException("Escreva a mensagem.");
        await using var con = await banco.AbrirAsync(ct);
        pacienteId ??= (await PacienteDoTelefone(con, null, n, ct))?.Item1;
        return (await Sql.ScalarAsync<long?>(con, null, """
            INSERT INTO econ.mensagens (atendimento_id, paciente_id, canal, tipo, destino, telefone, conteudo, status, direcao, modelo_id, arquivo_nome)
            VALUES (@a, @p, 'whatsapp', @tipo, @n, @n, @t, 'pendente', 'saida', @m, @arq) RETURNING id
            """, ct, ("a", atendimentoId), ("p", pacienteId), ("tipo", tipo), ("n", n), ("t", texto.Trim()), ("m", modeloId), ("arq", arquivoNome)))!.Value;
    }

    private const string EnvioInterrompido = "O envio do resultado não terminou. Confira e envie de novo pela lista Para entregar.";

    /// <summary>"Tentar de novo" numa mensagem que falhou. Resultado não: ele só sai pela lista Para entregar, conferindo o paciente.</summary>
    public static async Task ReenviarAsync(BancoEconcenter banco, long id, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        if (await Sql.ScalarAsync<bool>(con, null, "SELECT tipo = 'laudo' FROM econ.mensagens WHERE id = @id", ct, ("id", id)))
            throw new RegraNegocioException("Resultado não se reenvia por aqui. Use a lista Para entregar, que confere o paciente e o telefone.");
        await Sql.ExecAsync(con, null, "UPDATE econ.mensagens SET status = 'pendente', erro = NULL WHERE id = @id AND status = 'falhou'", ct, ("id", id));
    }

    /// <summary>
    /// Reserva até "limite" mensagens pendentes para este computador enviar (SKIP LOCKED: dois computadores nunca pegam a mesma).
    /// Também devolve para a fila as que ficaram presas em "enviando" há mais de 10 minutos.
    /// </summary>
    public static async Task<List<MensagemFila>> ReservarAsync(BancoEconcenter banco, int limite, long? soEsta = null, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        // resultado nunca volta sozinho para a fila: se o envio parou no meio, vira falha e alguém confere
        await Sql.ExecAsync(con, null, """
            UPDATE econ.mensagens SET status = 'falhou', erro = @e
             WHERE tipo = 'laudo' AND status IN ('pendente', 'enviando') AND direcao = 'saida' AND atualizado_em < now() - interval '10 minutes'
            """, ct, ("e", EnvioInterrompido));
        await Sql.ExecAsync(con, null, """
            UPDATE econ.mensagens SET status = 'pendente'
             WHERE status = 'enviando' AND direcao = 'saida' AND atualizado_em < now() - interval '10 minutes'
            """, ct);
        await using var c = Sql.Cmd(con, """
            UPDATE econ.mensagens m SET status = 'enviando', tentativas = m.tentativas + 1
             WHERE m.id IN (SELECT id FROM econ.mensagens
                             WHERE status = 'pendente' AND direcao = 'saida' AND (@id::bigint IS NULL OR id = @id::bigint)
                               AND (@id::bigint IS NOT NULL OR tipo <> 'laudo')
                               AND coalesce(agendada_para, now()) <= now()
                             ORDER BY id LIMIT @lim FOR UPDATE SKIP LOCKED)
            RETURNING m.id, m.telefone, m.tipo, m.conteudo, m.atendimento_id, m.paciente_id, m.modelo_id, m.arquivo_nome
            """, ("id", soEsta), ("lim", limite));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<MensagemFila>();
        while (await r.ReadAsync(ct))
            l.Add(new(r.GetInt64(0), r.Texto(1) ?? "", r.GetString(2), r.GetString(3), r.IsDBNull(4) ? null : r.GetInt64(4), r.IsDBNull(5) ? null : r.GetInt64(5),
                      r.IsDBNull(6) ? null : r.GetInt64(6), r.Texto(7)));
        return l;
    }

    public static async Task MarcarEnviadaAsync(BancoEconcenter banco, long id, string? idExterno, string conteudo, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await Sql.ExecAsync(con, null, """
            UPDATE econ.mensagens SET status = 'enviada', enviada_em = now(), id_externo = @x, conteudo = @c, erro = NULL WHERE id = @id
            """, ct, ("x", idExterno), ("c", conteudo), ("id", id));
    }

    public static async Task MarcarFalhaAsync(BancoEconcenter banco, long id, string erro, string? conteudo = null, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        await Sql.ExecAsync(con, null, "UPDATE econ.mensagens SET status = 'falhou', erro = @e, conteudo = coalesce(@c, conteudo) WHERE id = @id", ct,
            ("e", erro), ("c", conteudo), ("id", id));
    }

    // =================================================================== automáticas

    private const string Numero = """
        CASE WHEN length(econ.so_digitos(p.telefone)) IN (10, 11) THEN '55' || econ.so_digitos(p.telefone)
             WHEN econ.so_digitos(p.telefone) LIKE '55%' AND length(econ.so_digitos(p.telefone)) IN (12, 13) THEN econ.so_digitos(p.telefone) END
        """;

    /// <summary>
    /// Cria as mensagens automáticas que estão faltando (o texto sai do modelo na hora de enviar). Só para atendimentos
    /// marcados/alterados depois que a automática foi ligada. O índice único garante uma de cada tipo por atendimento,
    /// mesmo com vários computadores ao mesmo tempo. Retorna quantas criou.
    /// </summary>
    public static async Task<int> GerarAutomaticasAsync(BancoEconcenter banco, ConfigAutomaticas auto, DateTime agora, CancellationToken ct = default)
    {
        var desde = (auto.Desde ?? agora.ToUniversalTime()).ToUniversalTime();
        var amanha = DateOnly.FromDateTime(agora).AddDays(1);
        var criadas = 0;
        await using var con = await banco.AbrirAsync(ct);

        async Task Gerar(string tipo, string condicao, params (string, object?)[] p)
        {
            if (!auto.Ligadas.GetValueOrDefault(tipo)) return;
            if (await Sql.ScalarAsync<long?>(con, null, "SELECT id FROM econ.modelos_mensagem WHERE automatico = @t AND ativo LIMIT 1", ct, ("t", tipo)) is not { } modelo)
                return;
            try
            {
                criadas += await Sql.ExecAsync(con, null, $"""
                    INSERT INTO econ.mensagens (atendimento_id, paciente_id, canal, tipo, destino, telefone, conteudo, status, direcao, modelo_id)
                    SELECT a.id, p.id, 'whatsapp', @tipo, {Numero}, {Numero}, '', 'pendente', 'saida', @modelo
                      FROM econ.atendimentos a JOIN econ.pacientes p ON p.id = a.paciente_id
                     WHERE a.ativo AND p.whatsapp AND ({Numero}) IS NOT NULL
                       AND NOT EXISTS (SELECT 1 FROM econ.mensagens m WHERE m.atendimento_id = a.id AND m.tipo = @tipo AND m.direcao = 'saida')
                       AND {condicao}
                    """, ct, [.. p, ("tipo", tipo), ("modelo", modelo), ("desde", desde)]);
            }
            catch (PostgresException ex) when (Sql.EhUnico(ex)) { /* outro computador criou ao mesmo tempo: fica para o próximo ciclo */ }
        }

        await Gerar(MensagemAutomatica.Confirmacao,
            "a.criado_em >= @desde AND a.criado_em > now() - interval '2 days' AND a.data_hora > now() AND a.status IN ('agendado', 'confirmado')");
        if (TimeOnly.FromDateTime(agora) >= auto.HoraLembrete)
            await Gerar(MensagemAutomatica.Lembrete, """
                (a.data_hora AT TIME ZONE 'America/Fortaleza')::date = @amanha AND a.status IN ('agendado', 'confirmado', 'sem_resposta')
                AND a.data_hora > @desde
                AND NOT EXISTS (SELECT 1 FROM econ.mensagens c WHERE c.atendimento_id = a.id AND c.tipo = 'confirmacao' AND c.direcao = 'saida'
                                   AND c.criado_em > now() - interval '12 hours')
                """, ("amanha", amanha));
        await Gerar(MensagemAutomatica.Falta, "a.status = 'faltou' AND a.status_em >= @desde AND a.status_em > now() - interval '1 day'");
        // O resultado nunca sai sozinho: só pelo botão da tela de laudo, com o destinatário conferido.
        return criadas;
    }

    /// <summary>Modelo + variáveis do atendimento → texto pronto da automática. {cN} sem valor saem vazios.</summary>
    public static async Task<(string Texto, string? ModeloMeta, List<string> Parametros)> MontarAsync(BancoEconcenter banco, MensagemFila m,
                                                                                                    IReadOnlyDictionary<string, string?>? extras = null, CancellationToken ct = default)
    {
        var modelo = m.ModeloId is { } id ? (await ModelosAsync(banco, true, ct)).FirstOrDefault(x => x.Id == id) : null;
        if (modelo is null) return (m.Conteudo, null, []);
        var v = await VariaveisAsync(banco, m.PacienteId, m.AtendimentoId, ct);
        if (extras is not null) foreach (var (k, x) in extras) v[k] = x;
        // Na automática não há quem preencha: o que ficou sem valor sai vazio (nunca "{endereco}" para o paciente)
        foreach (var k in TextoMensagem.Marcadores(modelo.Texto))
            if (v.GetValueOrDefault(k) is null) v[k] = "";
        var parametros = TextoMensagem.Marcadores(modelo.Texto).Select(k => v.GetValueOrDefault(k) ?? "").ToList();
        return (TextoMensagem.Preencher(modelo.Texto, v), modelo.ModeloMeta, parametros);
    }

    // =================================================================== recebidas

    /// <summary>
    /// Guarda o que chegou (mensagem ou status). Resposta 1 confirma o atendimento da última confirmação/lembrete;
    /// 2 marca "pediu para remarcar". Retorna true se era novidade.
    /// </summary>
    public static async Task<bool> RegistrarEventoAsync(BancoEconcenter banco, EventoRecebido e, CancellationToken ct = default)
    {
        await using var con = await banco.AbrirAsync(ct);
        if (e.Tipo == "status")
        {
            if (e.IdExterno is null) return false;
            var novo = e.Status switch { "delivered" or "entregue" => "entregue", "read" or "lida" or "played" => "lida", "failed" or "falhou" => "falhou", _ => null };
            if (novo is null) return false;
            var ordem = new[] { "enviada", "entregue", "lida" };
            return await Sql.ExecAsync(con, null, """
                UPDATE econ.mensagens SET status = @s
                 WHERE direcao = 'saida' AND id_externo = @x AND status IN ('enviando', 'enviada', 'entregue')
                   AND (@s = 'falhou' OR array_position(@ordem, @s) > coalesce(array_position(@ordem, status), 0))
                """, ct, ("s", novo), ("x", e.IdExterno), ("ordem", ordem)) > 0;
        }
        if (Core.Dominio.WhatsApp.Numero(e.Telefone) is not { } n || string.IsNullOrWhiteSpace(e.Texto)) return false;
        await using var tx = await con.BeginTransactionAsync(ct);
        var pac = await PacienteDoTelefone(con, tx, n, ct);
        long id;
        try
        {
            id = (await Sql.ScalarAsync<long?>(con, tx, """
                INSERT INTO econ.mensagens (paciente_id, canal, tipo, destino, telefone, conteudo, status, direcao, id_externo, nome_contato, recebida_em)
                VALUES (@p, 'whatsapp', 'recebida', @n, @n, @t, 'recebida', 'entrada', @x, @nome, @em) RETURNING id
                """, ct, ("p", pac?.Item1), ("n", n), ("t", e.Texto.Trim()), ("x", e.IdExterno), ("nome", Sql.Nulo(e.Nome)),
                ("em", (e.Em ?? DateTime.UtcNow).ToUniversalTime())))!.Value;
        }
        catch (PostgresException ex) when (Sql.EhUnico(ex))
        {
            return false;   // já tinha chegado antes
        }
        if (Core.Dominio.WhatsApp.Interpretar(e.Texto) is { } resposta)
        {
            var valor = resposta == RespostaPaciente.Confirmar ? "1" : "2";
            long? at = null;
            await using (var c = Sql.Cmd(con, tx, """
                SELECT id, atendimento_id FROM econ.mensagens
                 WHERE telefone = @n AND direcao = 'saida' AND tipo IN ('confirmacao', 'lembrete') AND atendimento_id IS NOT NULL
                   AND criado_em > now() - interval '7 days' AND status <> 'falhou'
                 ORDER BY criado_em DESC LIMIT 1
                """, ("n", n)))
            await using (var r = await c.ExecuteReaderAsync(ct))
                if (await r.ReadAsync(ct))
                {
                    var origem = r.GetInt64(0);
                    at = r.GetInt64(1);
                    await r.DisposeAsync();
                    await Sql.ExecAsync(con, tx, "UPDATE econ.mensagens SET status = 'respondida', resposta = @r WHERE id = @id", ct, ("r", valor), ("id", origem));
                }
            await Sql.ExecAsync(con, tx, "UPDATE econ.mensagens SET resposta = @r, atendimento_id = @a WHERE id = @id", ct, ("r", valor), ("a", at), ("id", id));
            if (at is { } a && resposta == RespostaPaciente.Confirmar)
                await Sql.ExecAsync(con, tx, """
                    UPDATE econ.atendimentos SET status = 'confirmado' WHERE id = @a AND status IN ('agendado', 'sem_resposta')
                    """, ct, ("a", a));
        }
        await tx.CommitAsync(ct);
        return true;
    }

    /// <summary>Último evento da nuvem já lido (para buscar só os novos).</summary>
    public static async Task<long> CursorAsync(BancoEconcenter banco, CancellationToken ct = default) =>
        long.TryParse((await ConfiguracoesRepositorio.ObterAsync(banco, ct)).GetValueOrDefault("whatsapp.cursor_nuvem"), out var v) ? v : 0;

    public static Task SalvarCursorAsync(BancoEconcenter banco, long cursor, CancellationToken ct = default) =>
        ConfiguracoesRepositorio.SalvarAsync(banco, new Dictionary<string, string> { ["whatsapp.cursor_nuvem"] = cursor.ToString(CultureInfo.InvariantCulture) }, ct);
}
