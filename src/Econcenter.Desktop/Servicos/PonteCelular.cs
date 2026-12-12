using System.IO;
using Econcenter.Core.Voz;
using Econcenter.Dados;
using Econcenter.Dados.Celular;

namespace Econcenter.Desktop.Servicos;

/// <summary>
/// O celular da Dra. enquanto o programa está aberto com alguém logado:
///   • no Wi-Fi da clínica (sem nuvem): este PC serve a página do celular e atende ali mesmo (ServidorWifi);
///   • pela nuvem, se o serviço estiver configurado (PonteCelularLaco; um computador por vez, trava no banco).
/// </summary>
public sealed class PonteCelular : IAsyncDisposable
{
    private PonteCelularLaco? _laco;
    private ServidorWifi? _wifi;

    public string Situacao => _laco?.Situacao ?? "Desligada";
    public string SituacaoWifi => _wifi?.Situacao ?? "Desligado";
    /// <summary>Endereço deste PC para o celular (vai só no QR code).</summary>
    public string? EnderecoWifi => _wifi?.Endereco;
    public string? EnderecoCertificado => _wifi?.EnderecoCertificado;
    /// <summary>Impressão do certificado da clínica (vai no QR de autorizar, para o app Android).</summary>
    public string? ImpressaoCa => _wifi?.ImpressaoCa;
    /// <summary>Página para baixar o app Android neste PC (null se o APK não veio no instalador).</summary>
    public string? EnderecoApp => _wifi?.EnderecoApp is not null ? _wifi.EnderecoCertificado : null;

    public void Iniciar(BancoEconcenter banco)
    {
        if (_laco is not null) return;
        _laco = new PonteCelularLaco(banco);
        _laco.Iniciar();
        _wifi = new ServidorWifi(banco, nome =>
            PacoteDora.Grande(nome) is { } a && PacoteDora.Tem(VozDora.Pasta, a) ? Path.Combine(VozDora.Pasta, a.Nome) : null);
        _ = Task.Run(async () =>
        {
            try { await _wifi.IniciarAsync(); }
            catch (Exception ex) when (ex is IOException or System.Net.Sockets.SocketException or InvalidOperationException
                                       or Npgsql.NpgsqlException or System.Security.Cryptography.CryptographicException) { /* porta ocupada ou sem rede: só a nuvem */ }
        });
    }

    public async ValueTask DisposeAsync()
    {
        if (_wifi is not null) await _wifi.DisposeAsync();
        if (_laco is not null) await _laco.DisposeAsync();
        (_wifi, _laco) = (null, null);
    }
}
