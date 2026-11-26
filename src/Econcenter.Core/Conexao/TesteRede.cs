using System.Net;
using System.Net.Sockets;
using Econcenter.Core.Configuracao;

namespace Econcenter.Core.Conexao;

/// <summary>
/// Etapas 1 a 3 do teste de conexão (não dependem do driver do banco).
/// As etapas 4 e 5 ficam em Econcenter.Dados (TesteConexaoBanco).
/// </summary>
public static class TesteRede
{
    public static ResultadoEtapa LerConfig(string caminho, out ConfigIni? config)
    {
        config = null;
        try
        {
            config = ConfigIni.Ler(caminho);
            return new(EtapaTeste.LerConfig, "Ler o config.ini", true);
        }
        catch (ConfigIniException ex)
        {
            return new(EtapaTeste.LerConfig, "Ler o config.ini", false, ex.Codigo, ex.Message);
        }
    }

    public static async Task<(ResultadoEtapa Etapa, IPAddress[] Enderecos)> EncontrarServidorAsync(
        ConfigIni cfg, CancellationToken ct = default)
    {
        const string titulo = "Encontrar o computador servidor";
        try
        {
            var ips = await Dns.GetHostAddressesAsync(cfg.ServidorNome, ct);
            return ips.Length > 0
                ? (new(EtapaTeste.EncontrarServidor, titulo, true), ips)
                : (new(EtapaTeste.EncontrarServidor, titulo, false, ErrosConexaoCodigos.RedeNome,
                       $"nome {cfg.ServidorNome} não respondeu"), []);
        }
        catch (SocketException)
        {
            // O IP nunca é mostrado na tela; só o nome do computador.
            return (new(EtapaTeste.EncontrarServidor, titulo, false, ErrosConexaoCodigos.RedeNome,
                        $"nome {cfg.ServidorNome} não respondeu"), []);
        }
    }

    public static async Task<ResultadoEtapa> AbrirPortaAsync(
        ConfigIni cfg, IPAddress[] enderecos, TimeSpan? limite = null, CancellationToken ct = default)
    {
        const string titulo = "Abrir a porta do banco";
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(limite ?? TimeSpan.FromSeconds(4));
        try
        {
            using var tcp = new TcpClient();
            await tcp.ConnectAsync(enderecos, cfg.Porta, cts.Token);
            return new(EtapaTeste.AbrirPorta, titulo, true);
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException)
        {
            return new(EtapaTeste.AbrirPorta, titulo, false, ErrosConexaoCodigos.PortaRecusada,
                       "conexão recusada na porta configurada");
        }
    }
}
