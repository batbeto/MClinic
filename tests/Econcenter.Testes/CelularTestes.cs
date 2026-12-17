using System.Text.Json.Nodes;
using Econcenter.Core.Dominio;
using Econcenter.Dados;
using Econcenter.Dados.Celular;
using Econcenter.Dados.Impressao;
using Econcenter.Core.Celular;
using Econcenter.Nuvem;

namespace Econcenter.Testes;

/// <summary>
/// Parte 10 — o celular da Dra.: a cifra de ponta a ponta (igual à do navegador), o correio da nuvem (só repassa envelopes,
/// só de celular autorizado) e o agente no PC (o celular pede, o PC aplica com os mesmos repositórios).
/// </summary>
public class CelularCifraECorreioTestes
{
    // Vetor fixo, o mesmo de docs/marina/testes/celular.js (WebCrypto): o PC abre o que o navegador fecha, e vice-versa.
    public const string ChaveFixa = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8";
    public const string EnvelopeFixo = "ZGVmZ2hpamtsbW5vB3cdx1XJEvFLFjCau0RKhmC2JDCpCpoexvPRAsWqxHbMT8d4hn6jgf_rYw";
    public const string TextoFixo = "Olá, Doutora! {\"t\":\"fila\"}";

    [Fact]
    public void Cifra_abre_o_vetor_do_navegador_e_ida_e_volta()
    {
        var chave = CifraCelular.DeB64(ChaveFixa);
        Assert.Equal(TextoFixo, CifraCelular.Decifrar(chave, EnvelopeFixo));
        var env = CifraCelular.Cifrar(chave, "laudo");
        Assert.NotEqual(env, CifraCelular.Cifrar(chave, "laudo"));   // nonce novo a cada envelope
        Assert.Equal("laudo", CifraCelular.Decifrar(chave, env));
        Assert.Throws<InvalidDataException>(() => CifraCelular.Decifrar(CifraCelular.NovaChave(), env));          // outra chave
        Assert.Throws<InvalidDataException>(() => CifraCelular.Decifrar(chave, env[..^2] + (env[^2] == 'A' ? "B" : "A") + env[^1]));   // mexido
        Assert.Equal(64, CifraCelular.Canal(CifraCelular.NovoToken()).Length);
        Assert.Equal(Armazem.Hash("abc"), CifraCelular.Canal("abc"));   // o mesmo hash que a nuvem calcula
    }

    [Fact]
    public async Task Correio_so_aceita_celular_autorizado_e_entrega_na_espera()
    {
        var correio = new Correio();
        var canal = CifraCelular.Canal(CifraCelular.NovoToken());
        var agora = DateTime.UtcNow;
        Assert.Null(correio.Pedir(canal, "x", agora));        // ninguém registrou o celular
        correio.Canais([canal, "curto-demais"]);
        Assert.True(correio.Autorizado(canal));
        Assert.False(correio.Autorizado("curto-demais"));
        Assert.True(correio.ClinicaOnline(DateTime.UtcNow));

        var espera = correio.PedidosAsync(correio.Ultimo, TimeSpan.FromSeconds(5), default);
        Assert.False(espera.IsCompleted);
        var seq = correio.Pedir(canal, "envelope", agora);
        var chegou = await espera.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(seq, Assert.Single(chegou).Seq);
        Assert.Null(correio.Pedir(canal, new string('a', Correio.MaxPedido + 1), agora));   // grande demais

        Assert.Null(correio.Responder(CifraCelular.Canal("outro"), "r", agora));   // celular que não existe
        var r = correio.Responder(canal, "resposta", agora);
        var minhas = await correio.RespostasAsync(canal, seq!.Value, TimeSpan.Zero, default);
        Assert.Equal(r, Assert.Single(minhas).Seq);
        Assert.Empty(await correio.RespostasAsync(CifraCelular.Canal("outro"), 0, TimeSpan.Zero, default));

        correio.Canais([]);   // desativado na clínica: sai na hora
        Assert.False(correio.Autorizado(canal));
        Assert.Empty(await correio.RespostasAsync(canal, 0, TimeSpan.Zero, default));
    }
}

[Collection("banco")]
public class CelularAgenteTestes
{
    private static BancoEconcenter B => BancoTeste.Banco;

    private static async Task<(PonteCelularLaco Ponte, CelularAtivo Cel)> CelularAsync()
    {
        var (cel, endereco) = await CelularesRepositorio.AutorizarAsync(B, BancoTeste.UsuarioId, "Celular de teste", "https://nuvem.exemplo/");
        Assert.Matches(@"^https://nuvem\.exemplo/c#[A-Za-z0-9_-]{43}\.[A-Za-z0-9_-]{43}$", endereco);
        var ativo = (await CelularesRepositorio.AtivosAsync(B)).Single(c => c.Id == cel.Id);
        var (token, chave) = (endereco.Split('#')[1].Split('.')[0], endereco.Split('.')[^1]);
        Assert.Equal(CifraCelular.Canal(token), ativo.Canal);   // o banco só tem o hash
        Assert.Equal(chave, CifraCelular.B64(ativo.Chave));
        return (new PonteCelularLaco(B), ativo);
    }

    private static JsonObject P(string json) => (JsonObject)JsonNode.Parse(json)!;

    [FatoBanco]
    public async Task Autorizar_exige_nuvem_https_e_desativar_corta()
    {
        await Assert.ThrowsAsync<RegraNegocioException>(() => CelularesRepositorio.AutorizarAsync(B, BancoTeste.UsuarioId, "Cel", "http://sem-https"));
        await Assert.ThrowsAsync<RegraNegocioException>(() => CelularesRepositorio.AutorizarAsync(B, BancoTeste.UsuarioId, " ", "https://x.exemplo"));
        var (ponte, cel) = await CelularAsync();
        await using var _ = ponte;
        var linha = (await CelularesRepositorio.ListarAsync(B)).Single(c => c.Id == cel.Id);
        await Assert.ThrowsAsync<ConflitoEdicaoException>(() => CelularesRepositorio.DesativarAsync(B, cel.Id, linha.VersaoLinha + 1));
        await CelularesRepositorio.DesativarAsync(B, cel.Id, linha.VersaoLinha);
        Assert.DoesNotContain(await CelularesRepositorio.AtivosAsync(B), c => c.Id == cel.Id);
    }

    [FatoBanco]
    public async Task Celular_pede_e_o_PC_aplica_com_aviso_de_conflito()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        var (ponte, cel) = await CelularAsync();
        await using var _ = ponte;

        var r = await ponte.AtenderAsync(cel, P($$"""{"id":"1","t":"carregar","laudo":{{t.Laudo}}}"""), default);
        Assert.True(r["ok"]!.GetValue<bool>(), r.ToJsonString());
        Assert.Equal("1", r["id"]!.GetValue<string>());

        const string lote = """{"ids":{},"ops":[{"op":"propor","js":"p1","quem":{"onde":"celular","origem":"voz"},"prop":{"tipo":"tirar","est":"Baço","alvo":"Ecotextura preservada."}}]}""";
        r = await ponte.AtenderAsync(cel, P($$"""{"id":"2","t":"lote","laudo":{{t.Laudo}},"lote":{{lote}}}"""), default);
        Assert.True(r["ok"]!.GetValue<bool>(), r.ToJsonString());

        var onde = (string?)await LaudoDeTeste.ExecutarAsync(B, "SELECT max(onde) FROM econ.marina_historico WHERE laudo_id = @l", ("l", t.Laudo));
        Assert.Equal("celular", onde);

        r = await ponte.AtenderAsync(cel, P("""{"id":"3","t":"inventado"}"""), default);
        Assert.False(r["ok"]!.GetValue<bool>());
        r = await ponte.AtenderAsync(cel, P("""{"id":"4","t":"lote"}"""), default);
        Assert.Equal("Pedido do celular incompleto.", r["erro"]!.GetValue<string>());
    }

    [FatoBanco]
    public async Task Fila_do_PC_e_PDF_so_de_laudo_confirmado()
    {
        var t = await LaudoDeTeste.NovoAsync(B);
        var (ponte, cel) = await CelularAsync();
        await using var _ = ponte;

        var r = await ponte.AtenderAsync(cel, P($$"""{"id":"a","t":"pdf","laudo":{{t.Laudo}}}"""), default);
        Assert.Equal("Primeiro confirme o laudo, Doutora.", r["erro"]!.GetValue<string>());
        r = await ponte.AtenderAsync(cel, P($$"""{"id":"b","t":"fila_pc","laudo":{{t.Laudo}}}"""), default);
        Assert.False(r["ok"]!.GetValue<bool>());

        r = await ponte.AtenderAsync(cel, P($$"""{"id":"c","t":"finalizar","laudo":{{t.Laudo}},"forma":"clique"}"""), default);
        Assert.True(r["ok"]!.GetValue<bool>(), r.ToJsonString());

        r = await ponte.AtenderAsync(cel, P($$"""{"id":"d","t":"fila_pc","laudo":{{t.Laudo}}}"""), default);
        Assert.True(r["ok"]!.GetValue<bool>(), r.ToJsonString());
        r = await ponte.AtenderAsync(cel, P($$"""{"id":"e","t":"fila_pc","laudo":{{t.Laudo}}}"""), default);
        Assert.Equal("Esse laudo já está na fila do PC.", r["erro"]!.GetValue<string>());
        var item = Assert.Single(await ImpressaoRepositorio.FilaDoPcAsync(B), i => i.LaudoId == t.Laudo);
        await ImpressaoRepositorio.AssumirDaFilaAsync(B, item.Id, item.VersaoLinha, "Impressora de teste");
        Assert.DoesNotContain(await ImpressaoRepositorio.FilaDoPcAsync(B), i => i.LaudoId == t.Laudo);

        r = await ponte.AtenderAsync(cel, P($$"""{"id":"f","t":"pdf","laudo":{{t.Laudo}},"modo":"imprimir"}"""), default);
        Assert.True(r["ok"]!.GetValue<bool>(), r.ToJsonString());
        var pdf = Convert.FromBase64String(r["pdf"]!.GetValue<string>());
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
        Assert.EndsWith(".pdf", r["nome"]!.GetValue<string>());
    }
}
