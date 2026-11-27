using System.Globalization;
using System.Security.Cryptography;
using Econcenter.Core.Dominio;
using Econcenter.Dados.Impressao;
using Econcenter.Dados.Repositorios;

namespace Econcenter.Dados.Assinatura;

/// <summary>
/// "Assinar com certificado digital (ICP-Brasil)": gera o PDF de cada laudo pronto, assina no PSC em nuvem (PAdES),
/// grava o PDF assinado na pasta do servidor (é ele que vale como documento) e só então marca os laudos como assinados
/// (tipo icp_brasil, com o SHA-256 do arquivo). Se algo falhar no meio, nada fica marcado como assinado.
/// </summary>
public static class AssinaturaDigital
{
    /// <param name="cpf">Nuvem: CPF da médica. Certificado A1/A3: ignorado.</param>
    /// <param name="codigo">Nuvem: código do app do certificado. Certificado A1/A3: ignorado (o Windows pede o PIN).</param>
    public static async Task<int> AssinarAtendimentoAsync(BancoEconcenter banco, string? pastaBase, long atendimentoId, string? cpf, string? codigo,
                                                          HttpClient? http = null, CancellationToken ct = default)
    {
        var (cfg, _) = await ClientePsc.ConfigAsync(banco, ct);
        if (!cfg.Digital) throw new RegraNegocioException("Escolha a assinatura digital em Configurações › Assinatura.");
        if (string.IsNullOrWhiteSpace(pastaBase)) throw new RegraNegocioException("Sem pasta de arquivos: o PDF assinado precisa ficar guardado na pasta do servidor.");
        var cab = await LaudoRepositorio.CabecalhoAsync(banco, atendimentoId, ct) ?? throw new RegraNegocioException("Atendimento não encontrado.");
        var (clinica, logo) = await ClinicaRepositorio.ObterAsync(banco, ct);
        // Quem assina: o PSC em nuvem (CPF + código do app) ou o certificado A1/A3 deste computador
        Func<string, AssinadorPades.FuncaoAssinar> assinante;
        if (cfg.Modo == "nuvem")
        {
            if (!cfg.Pronta) throw new RegraNegocioException("Complete a assinatura em nuvem em Configurações › Assinatura (ID e chave do cliente).");
            var psc = new ClientePsc(cfg, http);
            var token = await psc.SessaoAsync(cpf ?? "", codigo ?? "", ct);
            assinante = alias => (_, hash, c) => psc.AssinarHashAsync(token, hash, alias, c);
        }
        else
        {
            var cert = AssinadorCertificado.Achar(cfg.Thumbprint);
            assinante = _ => (dados, _, _) => Task.FromResult(AssinadorCertificado.Cms(cert, dados));
        }

        var rel = Path.Combine("Laudos", cab.DataHora.ToString("yyyy", CultureInfo.InvariantCulture), cab.DataHora.ToString("MM", CultureInfo.InvariantCulture));
        try { Directory.CreateDirectory(Path.Combine(pastaBase, rel)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new RegraNegocioException($"Não deu para gravar na pasta {pastaBase}. Confira se o SERVIDOR está ligado.");
        }

        var assinados = new List<(long Id, string Caminho, byte[] Pdf)>();
        foreach (var e in await LaudoRepositorio.ExamesAsync(banco, atendimentoId, ct))
        {
            if (e.LaudoId is not { } id || e.Status is not (StatusLaudo.Pronto or StatusLaudo.ComMedica)) continue;
            var laudo = await LaudoRepositorio.LerAsync(banco, id, ct) ?? continue_();
            var pdf = await Task.Run(() => PdfLaudo.Gerar(new DocumentoLaudo(clinica, logo?.Bytes, cab, laudo)), ct);
            var assinado = await AssinadorPades.AssinarAsync(pdf, assinante(laudo.Codigo),
                clinica.ProfissionalNome ?? "Médica responsável", $"Laudo {laudo.Codigo} · {laudo.Exame}", DateTime.Now, ct);
            var nome = string.Concat($"{laudo.Codigo} {cab.PacienteNome} {laudo.Exame} (assinado).pdf".Where(c => !Path.GetInvalidFileNameChars().Contains(c)));
            assinados.Add((id, Path.Combine(rel, nome), assinado));
        }
        if (assinados.Count == 0) throw new RegraNegocioException("Não há laudo pronto para assinar neste atendimento.");

        foreach (var (_, caminho, pdf) in assinados) await File.WriteAllBytesAsync(Path.Combine(pastaBase, caminho), pdf, ct);
        await LaudoRepositorio.AssinarAsync(banco, atendimentoId, ct, "icp_brasil");
        await using var con = await banco.AbrirAsync(ct);
        foreach (var (id, caminho, pdf) in assinados)
            await Sql.ExecAsync(con, null, "UPDATE econ.laudos SET pdf_caminho = @c, hash_documento = @h WHERE id = @id", ct,
                ("c", caminho), ("h", Convert.ToHexString(SHA256.HashData(pdf)).ToLowerInvariant()), ("id", id));
        return assinados.Count;

        static LaudoEdicao continue_() => throw new RegraNegocioException("Laudo não encontrado.");
    }
}
