using Econcenter.Dados.Nuvem;
using Econcenter.Dados.Repositorios;

namespace Econcenter.Dados.WhatsApp;

public sealed record ResumoCiclo(int Geradas, int Enviadas, int Falhas, int Recebidas, string? Problema);

/// <summary>
/// O "carteiro" do WhatsApp. Roda em todo computador com o programa aberto (a fila usa SKIP LOCKED,
/// então dois computadores nunca mandam a mesma mensagem): cria as automáticas que faltam, envia a fila
/// e busca na nuvem o que os pacientes responderam.
/// </summary>
public static class Mensageiro
{
    public static async Task<ResumoCiclo> CicloAsync(BancoEconcenter banco, DateTime agora, HttpClient? http = null, CancellationToken ct = default)
    {
        var (cfg, auto, _) = await WhatsAppRepositorio.ConfigAsync(banco, ct);
        int geradas = 0, enviadas = 0, falhas = 0, recebidas = 0;
        string? problema = null;
        if (cfg.Habilitado)
        {
            geradas = await WhatsAppRepositorio.GerarAutomaticasAsync(banco, auto, agora, ct);
            (enviadas, falhas, problema) = await EnviarFilaAsync(banco, cfg, null, http, ct);
        }
        var (nuvem, _) = await ConfigNuvem.LerAsync(banco, ct);
        if (nuvem.Pronta)
        {
            try { recebidas = await BuscarRespostasAsync(banco, new ClienteNuvem(nuvem, http), ct); }
            catch (Core.Dominio.RegraNegocioException ex) { problema ??= ex.Message; }
        }
        return new(geradas, enviadas, falhas, recebidas, problema);
    }

    /// <summary>Envia já uma mensagem que acabou de entrar na fila (painel de atendimento).</summary>
    public static async Task<(bool Ok, string? Erro)> EnviarAgoraAsync(BancoEconcenter banco, long id, byte[]? arquivo = null, HttpClient? http = null,
                                                                       CancellationToken ct = default)
    {
        var (cfg, _, _) = await WhatsAppRepositorio.ConfigAsync(banco, ct);
        if (!cfg.Habilitado) return (false, "WhatsApp desligado em Integrações: a mensagem ficou na fila.");
        var (ok, falhas, problema) = await EnviarFilaAsync(banco, cfg, (id, arquivo), http, ct);
        return (ok > 0, falhas > 0 ? problema : null);
    }

    private static async Task<(int Ok, int Falhas, string? Problema)> EnviarFilaAsync(BancoEconcenter banco, ConfigWhatsApp cfg, (long Id, byte[]? Arquivo)? so,
                                                                                    HttpClient? http, CancellationToken ct)
    {
        IProvedorWhatsApp provedor;
        try { provedor = ProvedoresWhatsApp.Criar(cfg, http); }
        catch (ErroWhatsApp ex) { return (0, 0, ex.Message); }
        int ok = 0, falhas = 0;
        string? problema = null;
        foreach (var m in await WhatsAppRepositorio.ReservarAsync(banco, so is null ? 20 : 1, so?.Id, ct))
        {
            var texto = m.Conteudo;
            try
            {
                // API oficial: o aviso de resultado sai pelo modelo aprovado (fora de 24 h a Meta recusa texto livre).
                // Laudo corrigido fica em texto livre, porque o modelo perderia o "desconsidere o anterior".
                var resultadoPeloModelo = cfg.Provedor == "meta" && m is { Tipo: "laudo", ModeloId: not null, ArquivoNome: null }
                                          && !m.Conteudo.StartsWith(Entrega.EntregaResultado.AvisoCorrecao);
                var (pronto, modeloMeta, parametros) = string.IsNullOrEmpty(m.Conteudo) || resultadoPeloModelo
                    ? await WhatsAppRepositorio.MontarAsync(banco, m, await ExtrasAsync(banco, m, ct), ct)
                    : (m.Conteudo, null, []);
                if (resultadoPeloModelo && string.IsNullOrWhiteSpace(modeloMeta)) pronto = m.Conteudo;   // sem modelo aprovado: texto da tela
                texto = pronto;
                string? idExterno;
                if (m.ArquivoNome is not null && so?.Arquivo is { } arq)
                    idExterno = await provedor.EnviarDocumentoAsync(m.Telefone, arq, m.ArquivoNome, string.IsNullOrWhiteSpace(texto) ? null : texto, ct);
                else if (m.ArquivoNome is not null)
                    throw new ErroWhatsApp("O arquivo não está mais disponível: envie de novo pela tela de Laudos.");
                else if (modeloMeta is not null)
                    idExterno = await provedor.EnviarModeloAsync(m.Telefone, modeloMeta, parametros, texto, ct);
                else
                    idExterno = await provedor.EnviarTextoAsync(m.Telefone, texto, ct);
                await WhatsAppRepositorio.MarcarEnviadaAsync(banco, m.Id, idExterno, texto, ct);
                ok++;
            }
            catch (Exception ex) when (ex is ErroWhatsApp or Core.Dominio.RegraNegocioException)
            {
                await WhatsAppRepositorio.MarcarFalhaAsync(banco, m.Id, ex.Message, texto, ct);
                problema ??= ex.Message;
                falhas++;
            }
        }
        return (ok, falhas, problema);
    }

    /// <summary>{link} e {validade} do resultado (Fase 6: link do paciente).</summary>
    private static async Task<Dictionary<string, string?>> ExtrasAsync(BancoEconcenter banco, MensagemFila m, CancellationToken ct) =>
        m.AtendimentoId is { } at && await LinksRepositorio.UltimoAsync(banco, at, ct) is { } l
            ? new() { ["link"] = l.Url, ["codigo"] = l.Codigo, ["validade"] = l.ExpiraEm.ToString("dd/MM/yyyy") }
            : [];

    private static async Task<int> BuscarRespostasAsync(BancoEconcenter banco, ClienteNuvem nuvem, CancellationToken ct)
    {
        var cursor = await WhatsAppRepositorio.CursorAsync(banco, ct);
        var eventos = await nuvem.EventosAsync(cursor, ct);
        var novas = 0;
        foreach (var e in eventos.OrderBy(e => e.Seq))
        {
            if (await WhatsAppRepositorio.RegistrarEventoAsync(banco, e, ct) && e.Tipo != "status") novas++;
            cursor = Math.Max(cursor, e.Seq);
        }
        if (eventos.Count > 0) await WhatsAppRepositorio.SalvarCursorAsync(banco, cursor, ct);
        return novas;
    }
}
