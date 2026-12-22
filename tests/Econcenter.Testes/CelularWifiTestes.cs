using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Nodes;
using Econcenter.Dados;
using Econcenter.Dados.Celular;

namespace Econcenter.Testes;

/// <summary>
/// Celular no Wi-Fi da clínica, sem nuvem: a autoridade de certificado da clínica (uma só para todos os PCs), o certificado
/// de cada PC (confiável só com a autoridade instalada) e o PC servindo a página e atendendo o pedido cifrado do celular.
/// </summary>
[Collection("banco")]
public class CelularWifiTestes
{
    private static BancoEconcenter B => BancoTeste.Banco;

    [FatoBanco]
    public async Task Autoridade_e_uma_so_e_o_certificado_do_PC_so_vale_com_ela()
    {
        using var ca1 = await CertificadoLocal.AutoridadeAsync(B);
        using var ca2 = await CertificadoLocal.AutoridadeAsync(B);
        Assert.Equal(ca1.Thumbprint, ca2.Thumbprint);
        Assert.True(ca1.HasPrivateKey);
        using var pc = CertificadoLocal.Servidor(ca1, "SERVIDOR", [IPAddress.Parse("192.168.0.10")]);
        Assert.Contains("192.168.0.10", pc.Extensions.OfType<X509SubjectAlternativeNameExtension>().Single().EnumerateIPAddresses().Select(i => i.ToString()));
        using var cadeia = new X509Chain();
        cadeia.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        cadeia.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        cadeia.ChainPolicy.CustomTrustStore.Add(ca1);
        Assert.True(cadeia.Build(pc));                       // com a autoridade da clínica instalada: confiável
        using var semCa = new X509Chain();
        semCa.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        semCa.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        Assert.False(semCa.Build(pc));                       // sem ela: não
    }

    [FatoBanco]
    public async Task PC_serve_a_pagina_e_atende_o_celular_no_wifi()
    {
        if (CertificadoLocal.IpsDaRede().Count == 0) return;   // computador sem rede: nada a testar
        var t = await LaudoDeTeste.NovoAsync(B);
        var (cel, endereco) = await CelularesRepositorio.AutorizarAsync(B, BancoTeste.UsuarioId, "Celular Wi-Fi", "https://teste.local");
        var token = endereco.Split('#')[1].Split('.')[0];
        var chave = CifraCelular.DeB64(endereco.Split('.')[^1]);
        await using var wifi = new ServidorWifi(B, _ => null, 18443, 18480);
        await wifi.IniciarAsync();
        using var http = new HttpClient(new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, _, _, _) => true }) { BaseAddress = new Uri($"https://127.0.0.1:18443/") };
        using var simples = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:18480/") };
        Assert.Contains("certificado", await simples.GetStringAsync(""));
        Assert.Equal(HttpStatusCode.NotFound, (await simples.GetAsync("c")).StatusCode);   // sem HTTPS só o certificado
        Assert.Contains("EconCelular", await http.GetStringAsync("c"));
        // app Android: a impressão que vai no QR é a do certificado que o PC entrega; sem APK na pasta, nada de app
        Assert.Equal(Econcenter.Core.Celular.Pareamento.Impressao(await simples.GetByteArrayAsync("econcenter-clinica.crt")), wifi.ImpressaoCa);
        Assert.Equal(HttpStatusCode.NotFound, (await simples.GetAsync(ServidorWifi.NomeApp)).StatusCode);
        Assert.Null(wifi.EnderecoApp);
        // o celular conversa com o PC (a ponte registra o celular em até alguns segundos)
        http.DefaultRequestHeaders.Add("X-Econ-Celular", token);
        HttpResponseMessage r = null!;
        for (var i = 0; i < 40; i++) { r = await http.GetAsync("c/api/respostas?depois=-1"); if (r.IsSuccessStatusCode) break; await Task.Delay(250); }
        Assert.True(r.IsSuccessStatusCode, "o PC não registrou o celular");
        var ultimo = (await r.Content.ReadFromJsonAsync<JsonObject>())!["ultimo"]!.GetValue<long>();
        var pedido = new JsonObject { ["id"] = "w1", ["t"] = "carregar", ["laudo"] = t.Laudo }.ToJsonString();
        (await http.PostAsJsonAsync("c/api/pedido", new { blob = CifraCelular.Cifrar(chave, pedido) })).EnsureSuccessStatusCode();
        JsonObject? resposta = null;
        for (var fim = DateTime.UtcNow.AddSeconds(60); resposta is null && DateTime.UtcNow < fim;)   // por tempo, não por número de voltas: máquina carregada demora
        {
            var j = await http.GetFromJsonAsync<JsonObject>($"c/api/respostas?depois={ultimo}&esperar=5");
            foreach (var it in j!["itens"]!.AsArray())
            {
                var m = JsonNode.Parse(CifraCelular.Decifrar(chave, it!["blob"]!.GetValue<string>()))!.AsObject();
                if (m["id"]?.GetValue<string>() == "w1") resposta = m;
                ultimo = Math.Max(ultimo, it["seq"]!.GetValue<long>());
            }
        }
        Assert.NotNull(resposta);
        Assert.True(resposta!["ok"]!.GetValue<bool>(), resposta.ToJsonString());
        Assert.Contains(await ServidorWifi.AbertosAsync(B), e => e.EndsWith(":18443"));
        await wifi.DisposeAsync();   // a ponte anota o último acesso no celular: desliga antes para não disputar a versão
        await CelularesRepositorio.DesativarAsync(B, cel.Id, (await CelularesRepositorio.ListarAsync(B)).Single(c => c.Id == cel.Id).VersaoLinha);
    }
}
