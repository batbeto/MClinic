using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json.Nodes;
using Econcenter.Core.Dominio;
using Econcenter.Core.Laudo;
using Econcenter.Dados;
using Econcenter.Dados.Assinatura;
using Econcenter.Dados.Backup;
using Econcenter.Dados.Drive;
using Econcenter.Dados.Entrega;
using Econcenter.Dados.Impressao;
using Econcenter.Dados.Nuvem;
using Econcenter.Dados.Repositorios;
using Econcenter.Dados.WhatsApp;

namespace Econcenter.Testes;

public class AssinaturaDigitalTestes
{
    private static byte[] PdfDeExemplo() =>
        PdfFinanceiro.Gerar(new DocumentoFinanceiro(new DadosClinica { Nome = "Clínica Exemplo" }, "Relatório", "27/11/2026",
            [new LinhaRelatorio(new DateOnly(2026, 11, 27), new DateTime(2026, 11, 27, 13, 0, 0), "AT-000001", "Maria", "Abdome total", "Pix", 180m, 1)]));

    private static X509Certificate2 CertificadoDeTeste()
    {
        using var rsa = RSA.Create(2048);
        var req = new CertificateRequest("CN=Dra. Teste, O=ICP-Brasil (teste)", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var c = req.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddYears(1));
        return X509CertificateLoader.LoadPkcs12(c.Export(X509ContentType.Pfx, "x"), "x", X509KeyStorageFlags.Exportable);
    }

    [Fact]
    public async Task Pdf_assinado_em_pades_e_a_assinatura_confere()
    {
        var original = PdfDeExemplo();
        using var cert = CertificadoDeTeste();
        var assinado = await AssinadorPades.AssinarAsync(original, (dados, hash, _) =>
        {
            Assert.Equal(SHA256.HashData(dados), hash);
            return Task.FromResult(AssinadorCertificado.Cms(cert, dados, silencioso: true));
        }, "Dra. Teste", "Laudo LD-000001 · Abdome total", new DateTime(2026, 11, 27, 15, 0, 0));

        // Atualização incremental: o PDF original continua intacto no começo do arquivo
        Assert.Equal(original, assinado[..original.Length]);
        var texto = Encoding.Latin1.GetString(assinado);
        Assert.Contains("/SubFilter /ETSI.CAdES.detached", texto);
        Assert.Contains("/AcroForm", texto);
        Assert.EndsWith("%%EOF\n", texto);

        // O CMS confere com os bytes do ByteRange e tem o signing-certificate-v2
        var (dados, cms) = AssinadorPades.Extrair(assinado);
        var sc = new SignedCms(new ContentInfo(dados), detached: true);
        sc.Decode(cms);
        sc.CheckSignature(verifySignatureOnly: true);
        Assert.Contains(sc.SignerInfos[0].SignedAttributes.Cast<CryptographicAttributeObject>(), a => a.Oid.Value == "1.2.840.113549.1.9.16.2.47");

        // Mexer em um byte do conteúdo invalida a assinatura
        var adulterado = (byte[])assinado.Clone();
        adulterado[200] ^= 0x01;
        var (d2, c2) = AssinadorPades.Extrair(adulterado);
        var sc2 = new SignedCms(new ContentInfo(d2), detached: true);
        sc2.Decode(c2);
        Assert.ThrowsAny<CryptographicException>(() => sc2.CheckSignature(true));
    }

    [Fact]
    public async Task Psc_em_nuvem_monta_sessao_e_assinatura()
    {
        var http = new HttpFalso((r, _) => (HttpStatusCode.OK, r.RequestUri!.AbsolutePath.EndsWith("/token")
            ? """{"access_token":"TK","token_type":"Bearer"}"""
            : """{"signatures":[{"id":"1","raw_signature":"AQID"}]}"""));
        var psc = new ClientePsc(new ConfigAssinatura { Modo = "nuvem", Provedor = "birdid", ClientId = "CID", ClientSecret = "SEC", Habilitada = true }, new HttpClient(http));
        await Assert.ThrowsAsync<RegraNegocioException>(() => psc.SessaoAsync("123", "123456"));
        Assert.Equal("TK", await psc.SessaoAsync("123.456.789-01", "654 321"));
        Assert.Equal("https://api.birdid.com.br/v0/oauth/token", http.Pedidos[0].Req.RequestUri!.ToString());
        Assert.Contains("username=12345678901", http.Pedidos[0].Corpo);
        Assert.Contains("password=654321", http.Pedidos[0].Corpo);
        Assert.Equal([1, 2, 3], await psc.AssinarHashAsync("TK", new byte[32], "LD-000001"));
        var corpo = JsonNode.Parse(http.Pedidos[1].Corpo)!;
        Assert.Equal("2.16.840.1.101.3.4.2.1", corpo["hashes"]![0]!["hash_algorithm"]!.GetValue<string>());
        Assert.Equal("CMS", corpo["hashes"]![0]!["signature_format"]!.GetValue<string>());
    }
}

public class CopiaSegurancaTestes
{
    [Fact]
    public async Task Cifra_e_abre_so_com_a_senha_certa()
    {
        var dados = RandomNumberGenerator.GetBytes(2_500_000);   // 3 blocos
        using var cifrado = new MemoryStream();
        await CopiaSeguranca.CifrarAsync(new MemoryStream(dados), cifrado, "senha-das-copias");
        Assert.DoesNotContain("PGDMP", Encoding.Latin1.GetString(cifrado.ToArray()));

        using var aberto = new MemoryStream();
        await CopiaSeguranca.DecifrarAsync(new MemoryStream(cifrado.ToArray()), aberto, "senha-das-copias");
        Assert.Equal(dados, aberto.ToArray());

        await Assert.ThrowsAsync<RegraNegocioException>(() => CopiaSeguranca.DecifrarAsync(new MemoryStream(cifrado.ToArray()), new MemoryStream(), "errada"));
        var cortado = cifrado.ToArray()[..(int)(cifrado.Length - 1_100_000)];   // perdeu o último bloco
        await Assert.ThrowsAsync<RegraNegocioException>(() => CopiaSeguranca.DecifrarAsync(new MemoryStream(cortado), new MemoryStream(), "senha-das-copias"));
    }

    [Fact]
    public void Horario_das_copias()
    {
        var c = new ConfigBackup { Frequencia = "4h" };
        var hoje = new DateTime(2026, 11, 27, 15, 0, 0);
        Assert.True(CopiaSeguranca.NaHora(c, null, hoje));
        Assert.False(CopiaSeguranca.NaHora(c, hoje.AddHours(-2), hoje));
        Assert.True(CopiaSeguranca.NaHora(c, hoje.AddHours(-4), hoje));
        Assert.True(CopiaSeguranca.NaHora(c, new DateTime(2026, 11, 27, 19, 0, 0), new DateTime(2026, 11, 27, 20, 5, 0)));   // fim do dia
        Assert.False(CopiaSeguranca.NaHora(new ConfigBackup { Frequencia = "diario" }, hoje.AddDays(-1), hoje));
    }

    [Fact]
    public void Guarda_as_diarias_e_mensais()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "econ-bk-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pasta);
        try
        {
            var d0 = new DateTime(2026, 11, 27, 20, 0, 0);
            for (var i = 0; i < 100; i++)
                foreach (var h in new[] { 8, 20 })
                    File.WriteAllText(Path.Combine(pasta, $"econcenter_{d0.AddDays(-i).Date.AddHours(h):yyyy-MM-dd_HHmm}.econbk"), "x");
            CopiaSeguranca.Limpar(pasta, diarias: 30, mensais: 12);
            var ficaram = Directory.GetFiles(pasta).Select(Path.GetFileName).ToList();
            Assert.Contains("econcenter_2026-11-27_2000.econbk", ficaram);
            Assert.DoesNotContain("econcenter_2026-11-27_0800.econbk", ficaram);   // só a mais nova do dia
            // 30 dias (29/10 a 27/11) + a última de setembro e de agosto (a de outubro, 31/10, já está nas 30 diárias)
            Assert.Equal(30 + 2, ficaram.Count);
            Assert.Contains("econcenter_2026-09-30_2000.econbk", ficaram);
            Assert.Contains("econcenter_2026-08-31_2000.econbk", ficaram);
        }
        finally { Directory.Delete(pasta, true); }
    }

    [Fact]
    public void Pastas_do_laudo_no_drive() =>
        Assert.Equal(["Pacientes", "Maria Silva", "2026-11-27 Abdome total"],
            GoogleDrive.PastasDoLaudo("paciente", "Maria Silva", new DateTime(2026, 11, 27), "Abdome total"));
}

/// <summary>Entrega do resultado no PostgreSQL: pasta do servidor, link na nuvem e WhatsApp (HTTP falso).</summary>
[Collection("banco")]
public class Fase6EntregaBancoTestes
{
    private static BancoEconcenter B => BancoTeste.Banco;

    private static async Task<ConfirmacaoEnvio> Confirmar(long at)
    {
        var cab = (await LaudoRepositorio.CabecalhoAsync(B, at))!;
        return new(cab.PacienteId, (await EntregaResultado.SituacaoAsync(B, at)).Telefone!);
    }

    private static async Task<(long Pac, long At)> AtendimentoAssinado()
    {
        var (pac, at, ae) = await LaudoEstruturadoBancoTestes.CriarAtendimento(DateTime.Now, "aguardando", "Abdome total", 180m);
        await using (var con = await B.AbrirAsync())
        await using (var c = new Npgsql.NpgsqlCommand("UPDATE econ.pacientes SET telefone = @t WHERE id = @p", con))
        {
            c.Parameters.AddWithValue("t", "849" + Random.Shared.NextInt64(10_000_000, 99_999_999));
            c.Parameters.AddWithValue("p", pac);
            await c.ExecuteNonQueryAsync();
        }
        var l = (await LaudoRepositorio.AbrirAsync(B, ae, 0)).Laudo;
        l.Conclusao = "exame dentro da normalidade";
        await LaudoRepositorio.SalvarAsync(B, l);
        await LaudoRepositorio.MarcarProntoAsync(B, (await LaudoRepositorio.LerAsync(B, l.Id))!);
        await LaudoRepositorio.AssinarAsync(B, at);
        await LaudoRepositorio.LiberarAsync(B, l.Id);
        return (pac, at);
    }

    [FatoBanco]
    public async Task Guarda_na_pasta_publica_link_e_envia_pelo_whatsapp()
    {
        var (_, at) = await AtendimentoAssinado();
        var pasta = Path.Combine(Path.GetTempPath(), "econ-arquivos-" + Guid.NewGuid().ToString("N"));
        try
        {
            Assert.Equal(1, await EntregaResultado.GuardarNaPastaAsync(B, pasta, at));
            var s = await EntregaResultado.SituacaoAsync(B, at);
            Assert.Equal((1, 1), (s.LaudosAssinados, s.PdfsNaPasta));
            Assert.Single(Directory.GetFiles(pasta, "*.pdf", SearchOption.AllDirectories));

            // Nuvem e WhatsApp configurados com HTTP falso
            var (_, linhaN) = await ConfigNuvem.LerAsync(B);
            await ConfigNuvem.SalvarAsync(B, linhaN, "https://resultados.exemplo.com.br", new string('k', 32), "webhook-chave");
            var (cfg, auto, linhaW) = await WhatsAppRepositorio.ConfigAsync(B);
            (cfg.Provedor, cfg.InstanceId, cfg.Token, cfg.Habilitado) = ("zapi", "INST", "TOKEN", true);
            await WhatsAppRepositorio.SalvarConfigAsync(B, linhaW, cfg, MensagemAutomatica.Todas.ToDictionary(t => t.Valor, _ => false), auto.HoraLembrete);

            var http = new HttpFalso((r, _) => (HttpStatusCode.OK, r.RequestUri!.Host.Contains("resultados")
                ? $$"""{"url":"https://resultados.exemplo.com.br/r/abc"}""" : """{"messageId":"ZOK"}"""));
            // Onda 1: telefone ou paciente diferente do conferido na tela = nada sai
            var certa = await Confirmar(at);
            foreach (var errada in new[] { certa with { Telefone = "5584900000000" }, certa with { PacienteId = certa.PacienteId + 1 } })
                await Assert.ThrowsAsync<RegraNegocioException>(() => EntregaResultado.EnviarAsync(B, at, false, errada, new HttpClient(http)));
            Assert.Null((await EntregaResultado.SituacaoAsync(B, at)).EnviadoEm);
            var aviso = await EntregaResultado.EnviarAsync(B, at, comoPdf: false, await Confirmar(at), http: new HttpClient(http));
            Assert.Contains("Link do resultado enviado", aviso);
            var link = (await LinksRepositorio.UltimoAsync(B, at))!;
            Assert.Equal(6, link.Codigo.Length);
            var msg = JsonNode.Parse(http.Pedidos.Last().Corpo)!["message"]!.GetValue<string>();
            Assert.Contains("https://resultados.exemplo.com.br/r/abc", msg);
            Assert.Contains(link.Codigo, msg);
            Assert.Contains("multipart/form-data", http.Pedidos.First().Req.Content!.Headers.ContentType!.MediaType);

            // PDF direto pelo WhatsApp (documento) e laudo marcado como entregue
            await EntregaResultado.EnviarAsync(B, at, comoPdf: true, await Confirmar(at), http: new HttpClient(http));
            Assert.Contains("/send-document/pdf", http.Pedidos.Last().Req.RequestUri!.ToString());
            Assert.Equal(StatusLaudo.Entregue, (await LaudoRepositorio.ExamesAsync(B, at)).Single().Status);
            Assert.NotNull((await EntregaResultado.SituacaoAsync(B, at)).EnviadoEm);

            // Laudo corrigido depois de enviado: avisa, não sai sozinho e a mensagem diz que é correção
            Assert.False((await EntregaResultado.SituacaoAsync(B, at)).Corrigido);
            var laudoId = (await LaudoRepositorio.ExamesAsync(B, at)).Single().LaudoId!.Value;
            await LaudoRepositorio.ReabrirAsync(B, (await LaudoRepositorio.LerAsync(B, laudoId))!, podeRetificar: true, "medida errada");
            var novo = (await LaudoRepositorio.LerAsync(B, laudoId))!;
            novo.Conclusao = "corrigido";
            await LaudoRepositorio.MarcarProntoAsync(B, novo);
            var antes = http.Pedidos.Count;
            var (cfgAuto, autoAuto, linhaAuto) = await WhatsAppRepositorio.ConfigAsync(B);
            await WhatsAppRepositorio.SalvarConfigAsync(B, linhaAuto, cfgAuto, MensagemAutomatica.Todas.ToDictionary(t => t.Valor, _ => true), autoAuto.HoraLembrete);
            await LaudoRepositorio.AssinarAsync(B, at);
            await EntregaResultado.AposAssinarAsync(B, null, at);
            Assert.Equal(antes, http.Pedidos.Count);
            Assert.True((await EntregaResultado.SituacaoAsync(B, at)).Corrigido);
            await EntregaResultado.EnviarAsync(B, at, comoPdf: false, await Confirmar(at), http: new HttpClient(http));
            Assert.Contains("Corrigimos o resultado", JsonNode.Parse(http.Pedidos.Last().Corpo)!["message"]!.GetValue<string>());
            Assert.False((await EntregaResultado.SituacaoAsync(B, at)).Corrigido);

            // Cadastro diz que não recebe WhatsApp: o envio manual também respeita
            await using (var con = await B.AbrirAsync())
            await using (var c = new Npgsql.NpgsqlCommand("UPDATE econ.pacientes SET whatsapp = false WHERE id = (SELECT paciente_id FROM econ.atendimentos WHERE id = @a)", con))
            {
                c.Parameters.AddWithValue("a", at);
                await c.ExecuteNonQueryAsync();
            }
            var confirmada = await Confirmar(at);
            await Assert.ThrowsAsync<RegraNegocioException>(() => EntregaResultado.EnviarAsync(B, at, false, confirmada, new HttpClient(http)));

            await EntregaResultado.RevogarLinkAsync(B, at, new HttpClient(http));
            Assert.Null(await LinksRepositorio.UltimoAsync(B, at));
        }
        finally
        {
            if (Directory.Exists(pasta)) Directory.Delete(pasta, true);
            var (cfg, auto, linhaW) = await WhatsAppRepositorio.ConfigAsync(B);
            cfg.Habilitado = false;
            await WhatsAppRepositorio.SalvarConfigAsync(B, linhaW, cfg, MensagemAutomatica.Todas.ToDictionary(t => t.Valor, _ => false), auto.HoraLembrete);
        }
    }

    [FatoBanco]
    public async Task Entrega_em_maos_sai_da_lista_e_fica_registrada()
    {
        var (pac, at) = await AtendimentoAssinado();
        Assert.Contains(await Entregas.ParaEntregarAsync(B), x => x.AtendimentoId == at && x.SemAssinar == 0 && !x.Corrigido);
        await Assert.ThrowsAsync<RegraNegocioException>(() => Entregas.EntregarEmMaosAsync(B, at, pac + 999999, null));   // paciente trocado
        Assert.Equal(1, await Entregas.EntregarEmMaosAsync(B, at, pac, "  Ana (filha)  "));
        Assert.DoesNotContain(await Entregas.ParaEntregarAsync(B), x => x.AtendimentoId == at);
        var e = Assert.Single(await Entregas.EntreguesAsync(B), x => x.AtendimentoId == at);
        Assert.Equal(("Ana (filha)", (string?)null), (e.EmMaos, e.Mensagem));
        await Assert.ThrowsAsync<RegraNegocioException>(() => Entregas.EntregarEmMaosAsync(B, at, pac, null));   // já entregue
    }

    [FatoBanco]
    public async Task Recepcao_nao_le_o_texto_de_laudo_ainda_nao_assinado()
    {
        var (_, _, ae) = await LaudoEstruturadoBancoTestes.CriarAtendimento(DateTime.Now, "aguardando", "Abdome total", 180m);
        var l = (await LaudoRepositorio.AbrirAsync(B, ae, 0)).Laudo;
        l.Conclusao = "rascunho reservado";
        await LaudoRepositorio.SalvarAsync(B, l);
        await LaudoRepositorio.MarcarProntoAsync(B, (await LaudoRepositorio.LerAsync(B, l.Id))!);   // pronto, mas sem assinatura
        await LaudoRepositorio.LiberarAsync(B, l.Id);
        Assert.NotNull((await PacientesRepositorio.LaudoAsync(B, ae))!.Texto);   // quem faz laudo continua lendo

        var (_, login) = await Fase1AutorizacaoBancoTestes.UsuarioDoPerfilAsync("Recep");
        await using var recepcao = BancoTeste.OutroComputador("PC-RECEPCAO-LAUDO");
        await BancoTeste.EntrarAsync(recepcao, login, Fase1AutorizacaoBancoTestes.SenhaDeTeste);
        var guardado = (await PacientesRepositorio.LaudoAsync(recepcao, ae))!;
        Assert.Null(guardado.Texto);
    }

    [FatoBanco]
    public async Task Entrega_em_maos_recusa_o_que_foi_assinado_depois_de_conferido()
    {
        var (pac, at) = await AtendimentoAssinado();
        var item = Assert.Single(await Entregas.ParaEntregarAsync(B), x => x.AtendimentoId == at);
        Assert.Equal("Abdome total", item.Prontos);
        Assert.NotNull(item.AssinadoAte);
        await Assert.ThrowsAsync<RegraNegocioException>(() =>
            Entregas.EntregarEmMaosAsync(B, at, pac, null, item.AssinadoAte!.Value.AddSeconds(-1)));
        Assert.Contains(await Entregas.ParaEntregarAsync(B), x => x.AtendimentoId == at);
        Assert.Equal(1, await Entregas.EntregarEmMaosAsync(B, at, pac, null, item.AssinadoAte));
    }

    [FatoBanco]
    public async Task Envio_que_falha_nao_marca_entregue_e_resultado_nao_se_reenvia_sozinho()
    {
        var (_, at) = await AtendimentoAssinado();
        var (cfg, auto, linhaW) = await WhatsAppRepositorio.ConfigAsync(B);
        (cfg.Provedor, cfg.InstanceId, cfg.Token, cfg.Habilitado) = ("zapi", "INST", "TOKEN", true);
        await WhatsAppRepositorio.SalvarConfigAsync(B, linhaW, cfg, MensagemAutomatica.Todas.ToDictionary(t => t.Valor, _ => false), auto.HoraLembrete);
        try
        {
            var http = new HttpFalso((_, _) => (HttpStatusCode.InternalServerError, "{}"));
            var erro = await Assert.ThrowsAsync<RegraNegocioException>(async () =>
                await EntregaResultado.EnviarAsync(B, at, comoPdf: true, await Confirmar(at), http: new HttpClient(http)));
            Assert.Contains("Nada foi marcado como entregue", erro.Message);
            Assert.Equal(StatusLaudo.Assinado, (await LaudoRepositorio.ExamesAsync(B, at)).Single().Status);
            Assert.Contains(await Entregas.ParaEntregarAsync(B), x => x.AtendimentoId == at);

            long id;
            await using (var con = await B.AbrirAsync())
            await using (var c = new Npgsql.NpgsqlCommand("SELECT max(id) FROM econ.mensagens WHERE atendimento_id = @a AND tipo = 'laudo'", con))
            {
                c.Parameters.AddWithValue("a", at);
                id = (long)(await c.ExecuteScalarAsync())!;
            }
            await Assert.ThrowsAsync<RegraNegocioException>(() => WhatsAppRepositorio.ReenviarAsync(B, id));
            await using (var con = await B.AbrirAsync())
            await using (var c = new Npgsql.NpgsqlCommand("UPDATE econ.mensagens SET status = 'pendente' WHERE id = @id", con))
            {
                c.Parameters.AddWithValue("id", id);
                await c.ExecuteNonQueryAsync();
            }
            Assert.DoesNotContain(await WhatsAppRepositorio.ReservarAsync(B, 500), m => m.Id == id);
        }
        finally
        {
            var (cfgFim, autoFim, linhaFim) = await WhatsAppRepositorio.ConfigAsync(B);
            cfgFim.Habilitado = false;
            await WhatsAppRepositorio.SalvarConfigAsync(B, linhaFim, cfgFim, MensagemAutomatica.Todas.ToDictionary(t => t.Valor, _ => false), autoFim.HoraLembrete);
        }
    }
}
