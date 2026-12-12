using System.Net;
using System.Security.Cryptography;
using Econcenter.Core.Voz;

namespace Econcenter.Testes;

/// <summary>Parte 08 — a voz da Dora: o pacote só é aceito com o SHA-256 certo, e um endereço que falha passa para o próximo.</summary>
public class VozDoraTestes
{
    private sealed class Rede(Dictionary<string, byte[]> respostas) : HttpMessageHandler
    {
        public List<string> Pedidos { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            Pedidos.Add(r.RequestUri!.ToString());
            return Task.FromResult(respostas.TryGetValue(r.RequestUri.ToString(), out var b)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(b) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    private static string Sha(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();

    [Fact]
    public async Task Baixa_confere_o_hash_e_tenta_o_proximo_endereco()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "voz-teste-" + Guid.NewGuid().ToString("N"));
        var certo = "modelo de verdade"u8.ToArray();
        var adulterado = "modelo trocado!!!"u8.ToArray();   // mesmo tamanho, hash diferente
        var a = new PacoteDora.Arquivo("m.onnx", ["https://a/m", "https://b/m"], Sha(certo), certo.Length);
        var rede = new Rede(new() { ["https://a/m"] = adulterado, ["https://b/m"] = certo });
        try
        {
            Assert.True(await PacoteDora.BaixarAsync(pasta, new HttpClient(rede), default, [a]));
            Assert.Equal(certo, await File.ReadAllBytesAsync(Path.Combine(pasta, "m.onnx")));
            Assert.Equal(["https://a/m", "https://b/m"], rede.Pedidos);
            Assert.False(File.Exists(Path.Combine(pasta, "m.onnx.parte")));
            Assert.True(PacoteDora.Tem(pasta, a));

            var ruim = new PacoteDora.Arquivo("x.wasm", ["https://a/x"], Sha(certo), certo.Length);
            Assert.False(await PacoteDora.BaixarAsync(pasta, new HttpClient(new Rede(new() { ["https://a/x"] = adulterado })), default, [ruim]));
            Assert.False(File.Exists(Path.Combine(pasta, "x.wasm")));
        }
        finally { Directory.Delete(pasta, true); }
    }

    [Fact]
    public void Pacote_tem_o_modelo_e_o_motor_com_hash_e_https()
    {
        Assert.Equal(["kokoro-v1.0.int8.onnx", "ort-wasm-simd-threaded.wasm"], PacoteDora.Grandes.Select(g => g.Nome));
        Assert.All(PacoteDora.Grandes, g => { Assert.Equal(64, g.Sha256.Length); Assert.All(g.Enderecos, e => Assert.StartsWith("https://", e)); });
    }
}
