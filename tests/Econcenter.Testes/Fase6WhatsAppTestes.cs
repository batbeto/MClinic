using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Econcenter.Core.Dominio;
using Econcenter.Dados;
using Econcenter.Dados.Repositorios;
using Econcenter.Dados.Seguranca;
using Econcenter.Dados.WhatsApp;
using Econcenter.Nuvem;
using Npgsql;

namespace Econcenter.Testes;

/// <summary>HTTP falso: guarda os pedidos e responde o que o teste mandar.</summary>
internal sealed class HttpFalso(Func<HttpRequestMessage, string, (HttpStatusCode, string)> responder) : HttpMessageHandler
{
    public List<(HttpRequestMessage Req, string Corpo)> Pedidos { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var corpo = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
        Pedidos.Add((request, corpo));
        var (st, json) = responder(request, corpo);
        return new HttpResponseMessage(st) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }
}

public class WhatsAppRegrasTestes
{
    [Theory]
    [InlineData("(84) 9 9999-0000", "5584999990000")]
    [InlineData("84 3421-0000", "558434210000")]
    [InlineData("+55 84 99999-0000", "5584999990000")]
    [InlineData("084999990000", "5584999990000")]
    [InlineData("1234", null)]
    public void Numero_internacional(string entrada, string? esperado) => Assert.Equal(esperado, Core.Dominio.WhatsApp.Numero(entrada));

    [Theory]
    [InlineData("1", RespostaPaciente.Confirmar)]
    [InlineData(" Sim! ", RespostaPaciente.Confirmar)]
    [InlineData("2", RespostaPaciente.Remarcar)]
    [InlineData("quero remarcar", RespostaPaciente.Remarcar)]
    [InlineData("qual o endereço?", null)]
    public void Resposta_1_ou_2(string texto, RespostaPaciente? esperado) => Assert.Equal(esperado, Core.Dominio.WhatsApp.Interpretar(texto));

    [Fact]
    public void Campos_c1_c2_e_variaveis()
    {
        const string t = "Olá, {paciente}! O exame de {c1} custa R$ {c2}. Data: {data}. {c10} {c1}";
        Assert.Equal(["c1", "c2", "c10"], TextoMensagem.Campos(t));
        var v = new Dictionary<string, string?> { ["paciente"] = "Maria", ["c1"] = "Tireoide", ["c2"] = "200,00" };
        Assert.Equal("Olá, Maria! O exame de Tireoide custa R$ 200,00. Data: {data}. {c10} Tireoide", TextoMensagem.Preencher(t, v));
        Assert.Equal(["data", "c10"], TextoMensagem.Faltando(t, v));
        Assert.Equal(["pacinete"], TextoMensagem.Desconhecidas("Oi {pacinete}, {c3} {exames}"));
        Assert.Equal([new CampoMensagem("c1", "Exame"), new CampoMensagem("c2", "Campo 2")],
            TextoMensagem.CamposComRotulo("{c1} {c2}", [new CampoMensagem("c1", "Exame")]));
    }

    [Fact]
    public void Cofre_cifra_e_so_abre_com_a_mesma_senha()
    {
        var a = new CofreSegredos("senha-do-app");
        var dado = a.Cifrar("token-secreto");
        Assert.DoesNotContain("token-secreto", Encoding.UTF8.GetString(dado));
        Assert.Equal("token-secreto", a.Decifrar(dado));
        Assert.NotEqual(Convert.ToBase64String(dado), Convert.ToBase64String(a.Cifrar("token-secreto")));   // nonce novo
        Assert.Throws<RegraNegocioException>(() => new CofreSegredos("outra").Decifrar(dado));
    }

    [Fact]
    public async Task Zapi_monta_o_pedido_certo()
    {
        var http = new HttpFalso((_, _) => (HttpStatusCode.OK, """{"zaapId":"Z1","messageId":"M1"}"""));
        var p = ProvedoresWhatsApp.Criar(new ConfigWhatsApp { Provedor = "zapi", InstanceId = "INST", Token = "TOK", ClientToken = "CT" }, new HttpClient(http));
        Assert.Equal("M1", await p.EnviarTextoAsync("5584999990000", "Olá"));
        var (req, corpo) = http.Pedidos.Single();
        Assert.Equal("https://api.z-api.io/instances/INST/token/TOK/send-text", req.RequestUri!.ToString());
        Assert.Equal("CT", req.Headers.GetValues("Client-Token").Single());
        Assert.Equal("5584999990000", JsonNode.Parse(corpo)!["phone"]!.GetValue<string>());
    }

    [Fact]
    public async Task Uazapi_e_meta_montam_o_pedido_certo()
    {
        var http = new HttpFalso((r, _) => (HttpStatusCode.OK, r.RequestUri!.Host.Contains("facebook") ? """{"messages":[{"id":"wamid.X"}]}""" : """{"messageid":"U1"}"""));
        var uaz = ProvedoresWhatsApp.Criar(new ConfigWhatsApp { Provedor = "uazapi", Url = "https://x.uazapi.com/", Token = "T" }, new HttpClient(http));
        Assert.Equal("U1", await uaz.EnviarTextoAsync("5584999990000", "Oi"));
        Assert.Equal("https://x.uazapi.com/send/text", http.Pedidos[0].Req.RequestUri!.ToString());
        Assert.Equal("T", http.Pedidos[0].Req.Headers.GetValues("token").Single());

        var meta = ProvedoresWhatsApp.Criar(new ConfigWhatsApp { Provedor = "meta", PhoneNumberId = "123", Token = "EA" }, new HttpClient(http));
        Assert.Equal("wamid.X", await meta.EnviarModeloAsync("5584999990000", "confirmacao_exame", ["Maria", "27/11"], "texto"));
        var corpo = JsonNode.Parse(http.Pedidos[1].Corpo)!;
        Assert.Equal("confirmacao_exame", corpo["template"]!["name"]!.GetValue<string>());
        Assert.Equal("27/11", corpo["template"]!["components"]![0]!["parameters"]![1]!["text"]!.GetValue<string>());
        Assert.Equal("Bearer", http.Pedidos[1].Req.Headers.Authorization!.Scheme);
    }

    [Fact]
    public async Task Erro_do_provedor_vira_mensagem_clara()
    {
        var http = new HttpFalso((_, _) => (HttpStatusCode.Unauthorized, """{"error":"invalid token"}"""));
        var p = ProvedoresWhatsApp.Criar(new ConfigWhatsApp { Provedor = "zapi", InstanceId = "I", Token = "T" }, new HttpClient(http));
        var ex = await Assert.ThrowsAsync<ErroWhatsApp>(() => p.EnviarTextoAsync("5584999990000", "x"));
        Assert.Contains("recusou o token", ex.Message);
        Assert.Throws<ErroWhatsApp>(() => ProvedoresWhatsApp.Criar(new ConfigWhatsApp { Provedor = "uazapi" }));
    }
}

public class NuvemTestes
{
    [Fact]
    public void Webhooks_dos_tres_provedores()
    {
        var meta = WebhooksWhatsApp.Ler("meta", JsonNode.Parse("""
            {"entry":[{"changes":[{"value":{"contacts":[{"profile":{"name":"Maria"}}],
              "messages":[{"from":"5584999990000","id":"wamid.1","timestamp":"1764240000","type":"text","text":{"body":"1"}}],
              "statuses":[{"id":"wamid.0","status":"read","recipient_id":"5584999990000","timestamp":"1764240001"}]}}]}]}
            """));
        Assert.Equal(("mensagem", "5584999990000", "1", "Maria"), (meta[0].Tipo, meta[0].Telefone, meta[0].Texto, meta[0].Nome));
        Assert.Equal(("status", "wamid.0", "read"), (meta[1].Tipo, meta[1].Id, meta[1].Status));

        var zapi = WebhooksWhatsApp.Ler("zapi", JsonNode.Parse("""{"phone":"5584999990000","fromMe":false,"messageId":"Z9","momment":1764240000000,"text":{"message":"2"},"senderName":"João"}"""));
        Assert.Equal(("Z9", "2", "João"), (zapi.Single().Id, zapi.Single().Texto, zapi.Single().Nome));
        Assert.Empty(WebhooksWhatsApp.Ler("zapi", JsonNode.Parse("""{"phone":"5584","fromMe":true,"text":{"message":"eu"}}""")));

        var uaz = WebhooksWhatsApp.Ler("uazapi", JsonNode.Parse("""{"EventType":"messages","message":{"chatid":"5584999990000@s.whatsapp.net","text":"oi","messageid":"U5","fromMe":false,"senderName":"Ana"}}"""));
        Assert.Equal(("5584999990000", "oi", "U5"), (uaz.Single().Telefone, uaz.Single().Texto, uaz.Single().Id));
        Assert.Empty(WebhooksWhatsApp.Ler("uazapi", JsonNode.Parse("""{"EventType":"messages","message":{"chatid":"123@g.us","text":"grupo"}}""")));
    }

    [Fact]
    public void Assinatura_da_meta()
    {
        var corpo = Encoding.UTF8.GetBytes("""{"a":1}""");
        var sig = "sha256=" + Convert.ToHexString(System.Security.Cryptography.HMACSHA256.HashData(Encoding.UTF8.GetBytes("segredo"), corpo)).ToLowerInvariant();
        Assert.True(WebhooksWhatsApp.AssinaturaMetaValida(sig, corpo, "segredo"));
        Assert.False(WebhooksWhatsApp.AssinaturaMetaValida(sig, corpo, "outro"));
        Assert.False(WebhooksWhatsApp.AssinaturaMetaValida(null, corpo, "segredo"));
    }

    [Fact]
    public void Armazem_numera_eventos_e_guarda_resultado()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "econ-nuvem-" + Guid.NewGuid().ToString("N"));
        try
        {
            var a = new Armazem(pasta);
            a.Guardar([new Evento(0, "mensagem", "1", "5584", "oi", null, DateTime.UtcNow, null), new Evento(0, "mensagem", "2", "5584", "1", null, DateTime.UtcNow, null)]);
            Assert.Equal([1L, 2L], a.Depois(0).Select(e => e.Seq));
            Assert.Equal("1", new Armazem(pasta).Depois(1).Single().Texto);   // continua a numeração depois de reiniciar

            a.Publicar(new Resultado { TokenHash = Armazem.Hash("tok"), CodigoHash = Armazem.Hash("tok|123456"), Expira = DateTime.UtcNow.AddDays(30), Paciente = "Maria" },
                [("Laudo.pdf", Encoding.ASCII.GetBytes("%PDF-1.7 teste"))]);
            var r = a.Ler("tok")!;
            Assert.True(r.Valido(DateTime.UtcNow));
            Assert.Equal("%PDF", Encoding.ASCII.GetString(a.Pdf(r, 0)!, 0, 4));
            Assert.Null(a.Ler("outro"));
            Assert.Contains("123456", PaginaResultado.PedirCodigo(r, null) + "123456");   // página monta sem erro
            Assert.Contains("Baixar Laudo", PaginaResultado.Ver(r, "tok"));
        }
        finally { if (Directory.Exists(pasta)) Directory.Delete(pasta, true); }
    }
}

/// <summary>Fase 6 no PostgreSQL: mensagens padronizadas, fila, automáticas, respostas 1/2 e envio pelo Mensageiro.</summary>
[Collection("banco")]
public class Fase6WhatsAppBancoTestes
{
    private static BancoEconcenter B => BancoTeste.Banco;
    private static string Unico(string p) => $"{p} {Guid.NewGuid():N}"[..(p.Length + 9)];
    private static string TelefoneUnico() => "849" + Random.Shared.NextInt64(10_000_000, 99_999_999);

    private static async Task<long> ExameId(string nome)
    {
        await using var con = await B.AbrirAsync();
        await using var c = new NpgsqlCommand("SELECT id FROM econ.exames WHERE nome = @n AND ativo ORDER BY id LIMIT 1", con);
        c.Parameters.AddWithValue("n", nome);
        return (long)(await c.ExecuteScalarAsync())!;
    }

    private static async Task<(ResultadoMarcacao M, string Tel)> Marcar(DateTime quando)
    {
        var tel = TelefoneUnico();
        var m = await AgendaRepositorio.MarcarAsync(B, new MarcacaoEdicao
        {
            PacienteNovo = true, NovoNome = Unico("Paciente Zap"), NovoTelefone = tel, DataHora = quando,
            Exames = [new ExameEscolhido(await ExameId("Abdome total"))],
        });
        return (m, "55" + tel);
    }

    [FatoBanco]
    public async Task Mensagem_padronizada_com_campos()
    {
        await Assert.ThrowsAsync<RegraNegocioException>(() => WhatsAppRepositorio.SalvarModeloAsync(B, new ModeloMensagemEdicao { Nome = "x", Texto = "Oi {pacinete}" }));
        var id = await WhatsAppRepositorio.SalvarModeloAsync(B, new ModeloMensagemEdicao
        {
            Nome = Unico("Valor"), Texto = "O exame de {c1} custa R$ {c2}.", Rotulos = new() { ["c1"] = "Exame" },
        });
        var m = (await WhatsAppRepositorio.ModelosAsync(B)).Single(x => x.Id == id);
        Assert.StartsWith("MSG-", m.Codigo);
        Assert.Equal([new CampoMensagem("c1", "Exame"), new CampoMensagem("c2", "Campo 2")], m.CamposDoTexto);
        var v = await WhatsAppRepositorio.AlternarModeloAsync(B, id, m.VersaoLinha, false);
        Assert.DoesNotContain(await WhatsAppRepositorio.ModelosAsync(B), x => x.Id == id);
        await WhatsAppRepositorio.AlternarModeloAsync(B, id, v, true);
        // As 4 automáticas vêm prontas (V010)
        var autos = (await WhatsAppRepositorio.ModelosAsync(B)).Where(x => x.Automatico is not null).Select(x => x.Automatico).ToList();
        Assert.Contains("confirmacao", autos);
        Assert.Contains("lembrete", autos);
    }

    [FatoBanco]
    public async Task Automatica_resposta_1_confirma_e_fila_envia_uma_vez()
    {
        var antes = DateTime.UtcNow.AddSeconds(-2);
        var (m, tel) = await Marcar(DateTime.Now.AddDays(3));
        var auto = new ConfigAutomaticas(new Dictionary<string, bool> { ["confirmacao"] = true }, new TimeOnly(8, 0), antes);
        Assert.True(await WhatsAppRepositorio.GerarAutomaticasAsync(B, auto, DateTime.Now) >= 1);
        Assert.Equal(0, await WhatsAppRepositorio.GerarAutomaticasAsync(B, auto, DateTime.Now));
        var conversa = await WhatsAppRepositorio.MensagensAsync(B, tel);
        var msg = Assert.Single(conversa);   // gerar de novo não duplica
        Assert.Equal(("confirmacao", "pendente"), (msg.Tipo, msg.Status));

        // Vars do atendimento e texto montado do modelo
        var fila = new MensagemFila(msg.Id, tel, "confirmacao", "", m.AtendimentoId, m.PacienteId,
            (await WhatsAppRepositorio.ModelosAsync(B)).First(x => x.Automatico == "confirmacao").Id, null);
        var (texto, _, _) = await WhatsAppRepositorio.MontarAsync(B, fila);
        Assert.Contains("Abdome total", texto);
        Assert.Contains("Responda 1", texto);
        Assert.DoesNotContain("{", texto);

        // Reservar: a mesma mensagem não sai duas vezes
        var r1 = await WhatsAppRepositorio.ReservarAsync(B, 50, msg.Id);
        Assert.Single(r1);
        Assert.Empty(await WhatsAppRepositorio.ReservarAsync(B, 50, msg.Id));
        await WhatsAppRepositorio.MarcarEnviadaAsync(B, msg.Id, "EXT-" + msg.Id, texto);

        // Status de entrega e resposta "1" pela nuvem
        Assert.True(await WhatsAppRepositorio.RegistrarEventoAsync(B, new EventoRecebido(1, "status", "EXT-" + msg.Id, tel, null, null, null, "read")));
        Assert.Equal("lida", (await WhatsAppRepositorio.MensagensAsync(B, tel)).Single().Status);
        var idIn = "IN-" + Guid.NewGuid().ToString("N");
        Assert.True(await WhatsAppRepositorio.RegistrarEventoAsync(B, new EventoRecebido(2, "mensagem", idIn, tel, "1", "Paciente", DateTime.UtcNow, null)));
        Assert.False(await WhatsAppRepositorio.RegistrarEventoAsync(B, new EventoRecebido(3, "mensagem", idIn, tel, "1", "Paciente", DateTime.UtcNow, null)));   // repetida
        Assert.Equal(StatusAtendimento.Confirmado, (await AgendaRepositorio.ObterAsync(B, m.AtendimentoId))!.Status);
        var c = (await WhatsAppRepositorio.ConversasAsync(B, tel[^8..])).Single(x => x.Telefone == tel);
        Assert.Equal((1, m.PacienteId), (c.NaoLidas, c.PacienteId));
        await WhatsAppRepositorio.MarcarLidasAsync(B, tel);
        Assert.Equal(0, (await WhatsAppRepositorio.ConversasAsync(B, tel[^8..])).Single(x => x.Telefone == tel).NaoLidas);
    }

    [FatoBanco]
    public async Task Resposta_2_marca_pedido_de_remarcar()
    {
        var (m, tel) = await Marcar(DateTime.Now.AddDays(2));
        var id = await WhatsAppRepositorio.EnfileirarAsync(B, tel, "lembrete", "manual", m.PacienteId, m.AtendimentoId, null);
        await Exec("UPDATE econ.mensagens SET tipo = 'lembrete', status = 'enviada' WHERE id = @id", ("id", id));
        await WhatsAppRepositorio.RegistrarEventoAsync(B, new EventoRecebido(1, "mensagem", "IN2-" + id, tel, "2", null, DateTime.UtcNow, null));
        Assert.True((await WhatsAppRepositorio.ConversasAsync(B, tel[^8..])).Single(x => x.Telefone == tel).PediuRemarcar);
        Assert.Equal(StatusAtendimento.Agendado, (await AgendaRepositorio.ObterAsync(B, m.AtendimentoId))!.Status);
    }

    [FatoBanco]
    public async Task Mensageiro_envia_pela_zapi_e_guarda_falha()
    {
        var (_, tel) = await Marcar(DateTime.Now.AddDays(5));
        var (cfg, auto, linha) = await WhatsAppRepositorio.ConfigAsync(B);
        cfg.Provedor = "zapi"; cfg.InstanceId = "INST"; cfg.Token = "TOKEN-TESTE"; cfg.Habilitado = true;
        await WhatsAppRepositorio.SalvarConfigAsync(B, linha, cfg, MensagemAutomatica.Todas.ToDictionary(t => t.Valor, _ => false), auto.HoraLembrete);
        Assert.Equal("TOKEN-TESTE", (await WhatsAppRepositorio.ConfigAsync(B)).Config.Token);   // cifrado e lido de volta

        var ok = new HttpFalso((_, _) => (HttpStatusCode.OK, """{"messageId":"ZOK"}"""));
        var id = await WhatsAppRepositorio.EnfileirarAsync(B, tel, "Olá, teste do painel", "manual", null, null, null);
        Assert.Equal((true, (string?)null), await Mensageiro.EnviarAgoraAsync(B, id, http: new HttpClient(ok)));
        Assert.Equal("enviada", (await WhatsAppRepositorio.MensagensAsync(B, tel)).Single(x => x.Id == id).Status);

        var falha = new HttpFalso((_, _) => (HttpStatusCode.NotFound, "{}"));
        var id2 = await WhatsAppRepositorio.EnfileirarAsync(B, tel, "vai falhar", "manual", null, null, null);
        var (enviou, erro) = await Mensageiro.EnviarAgoraAsync(B, id2, http: new HttpClient(falha));
        Assert.False(enviou);
        Assert.Contains("instância", erro);
        var f = (await WhatsAppRepositorio.MensagensAsync(B, tel)).Single(x => x.Id == id2);
        Assert.Equal("falhou", f.Status);
        await WhatsAppRepositorio.ReenviarAsync(B, id2);
        Assert.Equal((true, (string?)null), await Mensageiro.EnviarAgoraAsync(B, id2, http: new HttpClient(ok)));

        cfg.Habilitado = false;   // deixa desligado para os outros testes
        await WhatsAppRepositorio.SalvarConfigAsync(B, (await WhatsAppRepositorio.ConfigAsync(B)).Linha, cfg,
            MensagemAutomatica.Todas.ToDictionary(t => t.Valor, _ => false), auto.HoraLembrete);
    }

    [FatoBanco]
    public async Task Meta_manda_o_resultado_pelo_modelo_aprovado_menos_o_corrigido()
    {
        var (m, tel) = await Marcar(DateTime.Now.AddDays(6));
        var (cfg, auto, linha) = await WhatsAppRepositorio.ConfigAsync(B);
        var desligadas = MensagemAutomatica.Todas.ToDictionary(t => t.Valor, _ => false);
        cfg.Provedor = "meta"; cfg.PhoneNumberId = "123"; cfg.Token = "EA-TESTE"; cfg.Habilitado = true;
        await WhatsAppRepositorio.SalvarConfigAsync(B, linha, cfg, desligadas, auto.HoraLembrete);
        var modelo = (await WhatsAppRepositorio.ModelosAsync(B)).First(x => x.Automatico == "resultado").Id;
        await Exec("UPDATE econ.modelos_mensagem SET modelo_meta = 'resultado_pronto' WHERE id = @id", ("id", modelo));
        try
        {
            var http = new HttpFalso((_, _) => (HttpStatusCode.OK, """{"messages":[{"id":"wamid.R"}]}"""));
            var id = await WhatsAppRepositorio.EnfileirarAsync(B, tel, "Resultado pronto", "laudo", m.PacienteId, m.AtendimentoId, modelo);
            Assert.True((await Mensageiro.EnviarAgoraAsync(B, id, http: new HttpClient(http))).Ok);
            Assert.Contains("\"type\":\"template\"", http.Pedidos.Last().Corpo);
            Assert.Contains("resultado_pronto", http.Pedidos.Last().Corpo);

            var id2 = await WhatsAppRepositorio.EnfileirarAsync(B, tel, Econcenter.Dados.Entrega.EntregaResultado.AvisoCorrecao + " link", "laudo",
                m.PacienteId, m.AtendimentoId, modelo);
            Assert.True((await Mensageiro.EnviarAgoraAsync(B, id2, http: new HttpClient(http))).Ok);
            Assert.Contains("\"type\":\"text\"", http.Pedidos.Last().Corpo);
        }
        finally
        {
            await Exec("UPDATE econ.modelos_mensagem SET modelo_meta = NULL WHERE id = @id", ("id", modelo));
            cfg.Habilitado = false;
            await WhatsAppRepositorio.SalvarConfigAsync(B, (await WhatsAppRepositorio.ConfigAsync(B)).Linha, cfg, desligadas, auto.HoraLembrete);
        }
    }

    private static async Task Exec(string sql, params (string, object?)[] p)
    {
        await using var con = await B.AbrirAsync();
        await using var c = new NpgsqlCommand(sql, con);
        foreach (var (n, v) in p) c.Parameters.AddWithValue(n, v ?? DBNull.Value);
        await c.ExecuteNonQueryAsync();
    }
}
