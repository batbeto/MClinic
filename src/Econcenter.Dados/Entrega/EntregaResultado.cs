using System.Globalization;
using System.Security.Cryptography;
using Econcenter.Core.Dominio;
using Econcenter.Core.Laudo;
using Econcenter.Dados.Impressao;
using Econcenter.Dados.Nuvem;
using Econcenter.Dados.Repositorios;
using Econcenter.Dados.WhatsApp;

namespace Econcenter.Dados.Entrega;

/// <summary>Como está a entrega do resultado de um atendimento (mostrado na tela de Laudos).</summary>
public sealed record SituacaoEntrega(long AtendimentoId, string? Telefone, bool WhatsAppLigado, bool NuvemPronta, int LaudosAssinados,
                                     int PdfsNaPasta, LinkResultado? Link, DateTime? EnviadoEm, string? UltimoErro)
{
    /// <summary>Um laudo foi corrigido e reassinado depois de o resultado sair: o paciente tem a versão antiga.</summary>
    public bool Corrigido { get; init; }
}

/// <summary>
/// Entrega do resultado depois da assinatura: guarda o PDF na pasta do servidor (\\SERVIDOR\Econcenter, espelhada no Drive),
/// publica o link do paciente na nuvem (com código de acesso e validade) e manda pelo WhatsApp — o link ou o próprio PDF.
/// </summary>
public static class EntregaResultado
{
    public const int ValidadeDias = 30;
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Pasta dos arquivos deste computador (config.ini › [Arquivos]); o app preenche depois do login.</summary>
    public static string? PastaArquivos { get; set; }

    /// <summary>
    /// PDFs dos laudos assinados do atendimento (um por exame). Laudo com assinatura digital (ICP-Brasil) usa sempre o arquivo
    /// assinado da pasta do servidor — nunca um PDF gerado de novo, que não teria a assinatura.
    /// </summary>
    public static async Task<List<(long LaudoId, string Nome, byte[] Pdf)>> GerarPdfsAsync(BancoEconcenter banco, long atendimentoId, CancellationToken ct = default)
    {
        var cab = await LaudoRepositorio.CabecalhoAsync(banco, atendimentoId, ct) ?? throw new RegraNegocioException("Atendimento não encontrado.");
        var (clinica, logo) = await ClinicaRepositorio.ObterAsync(banco, ct);
        var l = new List<(long, string, byte[])>();
        foreach (var e in await LaudoRepositorio.ExamesAsync(banco, atendimentoId, ct))
        {
            if (e.LaudoId is not { } id || e.Status is not (StatusLaudo.Assinado or StatusLaudo.Entregue)) continue;
            var (tipo, caminho) = await AssinaturaDoLaudo(banco, id, ct);
            if (tipo == "icp_brasil")
            {
                var arq = caminho is null || PastaArquivos is null ? null : Path.Combine(PastaArquivos, caminho);
                if (arq is null || !File.Exists(arq))
                    throw new RegraNegocioException($"O PDF assinado digitalmente de {e.Exame} não foi encontrado na pasta do servidor.");
                l.Add((id, NomeArquivo($"Laudo {e.Exame} (assinado)"), await File.ReadAllBytesAsync(arq, ct)));
                continue;
            }
            var laudo = await LaudoRepositorio.LerAsync(banco, id, ct);
            if (laudo is null) continue;
            var pdf = await Task.Run(() => PdfLaudo.Gerar(new DocumentoLaudo(clinica, logo?.Bytes, cab, laudo)), ct);
            l.Add((id, NomeArquivo($"Laudo {e.Exame}"), pdf));
        }
        if (l.Count == 0) throw new RegraNegocioException("Este atendimento ainda não tem laudo assinado.");
        return l;
    }

    private static async Task<(string? Tipo, string? Caminho)> AssinaturaDoLaudo(BancoEconcenter banco, long laudoId, CancellationToken ct)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Repositorios.Sql.Cmd(con, "SELECT tipo_assinatura, pdf_caminho FROM econ.laudos WHERE id = @id", ("id", laudoId));
        await using var r = await c.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? (r.Texto(0), r.Texto(1)) : (null, null);
    }

    private static string NomeArquivo(string s) => string.Concat(s.Where(c => !Path.GetInvalidFileNameChars().Contains(c))).Trim() + ".pdf";

    /// <summary>
    /// Guarda os PDFs na pasta do servidor em Laudos\AAAA\MM\ e grava em laudos.pdf_caminho o caminho relativo e o SHA-256.
    /// Retorna quantos guardou. Pasta inacessível vira mensagem clara (a assinatura não é desfeita).
    /// </summary>
    public static async Task<int> GuardarNaPastaAsync(BancoEconcenter banco, string pastaBase, long atendimentoId, CancellationToken ct = default)
    {
        var cab = await LaudoRepositorio.CabecalhoAsync(banco, atendimentoId, ct) ?? throw new RegraNegocioException("Atendimento não encontrado.");
        var pdfs = await GerarPdfsAsync(banco, atendimentoId, ct);
        var rel = Path.Combine("Laudos", cab.DataHora.ToString("yyyy", PtBr), cab.DataHora.ToString("MM", PtBr));
        try { Directory.CreateDirectory(Path.Combine(pastaBase, rel)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new RegraNegocioException($"Não deu para gravar na pasta {pastaBase}. Confira se o SERVIDOR está ligado e a pasta compartilhada.");
        }
        await using var con = await banco.AbrirAsync(ct);
        foreach (var (laudoId, nome, pdf) in pdfs)
        {
            if ((await AssinaturaDoLaudo(banco, laudoId, ct)).Tipo == "icp_brasil") continue;   // o arquivo assinado já está lá: não sobrescreve
            var codigo = await Repositorios.Sql.ScalarAsync<string>(con, null, "SELECT codigo FROM econ.laudos WHERE id = @id", ct, ("id", laudoId));
            var arquivo = Path.Combine(rel, NomeArquivo($"{codigo} {cab.PacienteNome} {Path.GetFileNameWithoutExtension(nome)}"));
            await File.WriteAllBytesAsync(Path.Combine(pastaBase, arquivo), pdf, ct);
            await Repositorios.Sql.ExecAsync(con, null, "UPDATE econ.laudos SET pdf_caminho = @c, hash_documento = @h WHERE id = @id", ct,
                ("c", arquivo), ("h", Convert.ToHexString(SHA256.HashData(pdf)).ToLowerInvariant()), ("id", laudoId));
        }
        return pdfs.Count;
    }

    public static async Task<SituacaoEntrega> SituacaoAsync(BancoEconcenter banco, long atendimentoId, CancellationToken ct = default)
    {
        var (wa, _, _) = await WhatsAppRepositorio.ConfigAsync(banco, ct);
        var (nuvem, _) = await ConfigNuvem.LerAsync(banco, ct);
        var link = await LinksRepositorio.UltimoAsync(banco, atendimentoId, ct);
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Repositorios.Sql.Cmd(con, """
            SELECT p.telefone,
                   (SELECT count(*) FROM econ.laudos l JOIN econ.atendimento_exames ae ON ae.id = l.atendimento_exame_id
                     WHERE ae.atendimento_id = a.id AND ae.ativo AND l.ativo AND l.status IN ('assinado', 'entregue'))::int,
                   (SELECT count(*) FROM econ.laudos l JOIN econ.atendimento_exames ae ON ae.id = l.atendimento_exame_id
                     WHERE ae.atendimento_id = a.id AND ae.ativo AND l.ativo AND l.pdf_caminho IS NOT NULL)::int,
                   (SELECT max(m.enviada_em) FROM econ.mensagens m WHERE m.atendimento_id = a.id AND m.tipo IN ('laudo', 'resultado') AND m.status <> 'falhou'),
                   (SELECT m.erro FROM econ.mensagens m WHERE m.atendimento_id = a.id AND m.tipo IN ('laudo', 'resultado') AND m.status = 'falhou'
                     ORDER BY m.id DESC LIMIT 1),
                   EXISTS (SELECT 1 FROM econ.laudos l JOIN econ.atendimento_exames ae ON ae.id = l.atendimento_exame_id
                            WHERE ae.atendimento_id = a.id AND ae.ativo AND l.ativo AND l.status = 'assinado'
                              AND (EXISTS (SELECT 1 FROM econ.laudo_transicoes t WHERE t.laudo_id = l.id AND t.para = 'entregue')
                                   OR EXISTS (SELECT 1 FROM econ.laudo_transicoes t WHERE t.laudo_id = l.id AND t.para = 'rascunho'
                                                 AND t.em > (SELECT min(m.enviada_em) FROM econ.mensagens m
                                                              WHERE m.atendimento_id = a.id AND m.tipo IN ('laudo', 'resultado') AND m.status <> 'falhou'))))
              FROM econ.atendimentos a JOIN econ.pacientes p ON p.id = a.paciente_id WHERE a.id = @a
            """, ("a", atendimentoId));
        await using var r = await c.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) throw new RegraNegocioException("Atendimento não encontrado.");
        return new(atendimentoId, Core.Dominio.WhatsApp.Numero(r.Texto(0)), wa.Habilitado && wa.Falta() is null, nuvem.Pronta, r.GetInt32(1), r.GetInt32(2),
                   link, r.DataHora(3)?.ToLocalTime(), r.Texto(4)) { Corrigido = r.GetBoolean(5) };
    }

    /// <summary>Publica os PDFs na nuvem e cria o link (substitui o anterior). Retorna o link com o código de acesso.</summary>
    public static async Task<LinkResultado> PublicarLinkAsync(BancoEconcenter banco, long atendimentoId, HttpClient? http = null, CancellationToken ct = default)
    {
        var (nuvem, _) = await ConfigNuvem.LerAsync(banco, ct);
        if (!nuvem.Pronta) throw new RegraNegocioException("Configure o serviço na nuvem em Integrações para mandar o link do resultado.");
        var cab = await LaudoRepositorio.CabecalhoAsync(banco, atendimentoId, ct) ?? throw new RegraNegocioException("Atendimento não encontrado.");
        var (clinica, _) = await ClinicaRepositorio.ObterAsync(banco, ct);
        var pdfs = await GerarPdfsAsync(banco, atendimentoId, ct);
        var token = LinksRepositorio.NovoToken();
        var codigo = LinksRepositorio.NovoCodigo();
        var expira = DateTime.Now.Date.AddDays(ValidadeDias + 1).AddSeconds(-1);
        var titulo = pdfs.Count == 1 ? Path.GetFileNameWithoutExtension(pdfs[0].Nome).Replace("Laudo ", "Ultrassonografia · ") : $"{pdfs.Count} laudos de ultrassonografia";
        var primeiro = cab.PacienteNome.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? cab.PacienteNome;
        var url = await new ClienteNuvem(nuvem, http).PublicarAsync(token, codigo, expira, PtBr.TextInfo.ToTitleCase(primeiro.ToLowerInvariant()), titulo,
            clinica.Nome, string.Join("/", new[] { clinica.Cidade, clinica.Uf }.Where(x => !string.IsNullOrWhiteSpace(x))), pdfs.Select(p => (p.Nome, p.Pdf)).ToList(), ct);
        await LinksRepositorio.CriarAsync(banco, atendimentoId, token, url, codigo, expira, titulo, pdfs.Count, ct);
        return (await LinksRepositorio.UltimoAsync(banco, atendimentoId, ct))!;
    }

    public const string AvisoCorrecao = "Corrigimos o resultado do seu exame. Desconsidere o anterior.";

    /// <summary>
    /// Manda o resultado pelo WhatsApp agora: o link (texto da mensagem padronizada "Resultado pronto", com link e código)
    /// ou os PDFs como documento. Marca os laudos como entregues quando sai. Retorna o aviso para a tela.
    /// </summary>
    public static async Task<string> EnviarAsync(BancoEconcenter banco, long atendimentoId, bool comoPdf, ConfirmacaoEnvio confirmacao, HttpClient? http = null, CancellationToken ct = default)
    {
        var s = await SituacaoAsync(banco, atendimentoId, ct);
        if (s.Telefone is null) throw new RegraNegocioException("O paciente não tem celular com WhatsApp no cadastro.");
        if (!s.WhatsAppLigado) throw new RegraNegocioException("O WhatsApp está desligado em Integrações.");
        var cab = (await LaudoRepositorio.CabecalhoAsync(banco, atendimentoId, ct))!;
        await using (var conW = await banco.AbrirAsync(ct))
            if (!await Repositorios.Sql.ScalarAsync<bool>(conW, null, "SELECT whatsapp FROM econ.pacientes WHERE id = @p", ct, ("p", cab.PacienteId)))
                throw new RegraNegocioException("O cadastro diz que este paciente não recebe WhatsApp. Entregue em mãos ou mude o cadastro.");
        // Onda 1: só sai para quem a pessoa conferiu na tela; cadastro mudou no meio do caminho = confere de novo
        if (confirmacao.PacienteId != cab.PacienteId || confirmacao.Telefone != s.Telefone)
            throw new RegraNegocioException("O paciente ou o telefone mudou. Confira o destinatário e envie de novo.");
        var modelo = (await WhatsAppRepositorio.ModelosAsync(banco, false, ct)).FirstOrDefault(m => m.Automatico == MensagemAutomatica.Resultado);
        // o que está assinado agora é o que vai sair; o que for assinado (ou mudar) durante o envio não é marcado como entregue
        var vaiSair = await AssinadosAsync(banco, atendimentoId, ct);
        var erros = new List<string>();
        var enviados = 0;
        if (comoPdf)
        {
            foreach (var (_, nome, pdf) in await GerarPdfsAsync(banco, atendimentoId, ct))
            {
                var id = await WhatsAppRepositorio.EnfileirarAsync(banco, s.Telefone, $"{(s.Corrigido ? "Resultado corrigido (desconsidere o anterior)" : "Resultado")}: {Path.GetFileNameWithoutExtension(nome)}", "laudo",
                    cab.PacienteId, atendimentoId, null, nome, ct);
                var (ok, erro) = await Mensageiro.EnviarAgoraAsync(banco, id, pdf, http, ct);
                if (ok) enviados++; else erros.Add(erro ?? "não enviado");
            }
        }
        else
        {
            var link = s.Link;
            if (link is not null && await LinkAnteriorAAssinaturaAsync(banco, link.Id, atendimentoId, ct))
            {
                await RevogarLinkAsync(banco, atendimentoId, http, ct);   // laudo retificado: o link antigo sai do ar
                link = null;
            }
            link ??= await PublicarLinkAsync(banco, atendimentoId, http, ct);
            var v = await WhatsAppRepositorio.VariaveisAsync(banco, cab.PacienteId, atendimentoId, ct);
            (v["link"], v["codigo"], v["validade"]) = (link.Url, link.Codigo, link.ExpiraEm.ToString("dd/MM/yyyy", PtBr));
            var texto = modelo is null
                ? $"Olá, {v["paciente"]}! O resultado do seu exame está pronto.\nVeja o laudo aqui: {link.Url}\nCódigo de acesso: {link.Codigo}"
                : TextoMensagem.Preencher(modelo.Texto, v);
            if (s.Corrigido) texto = AvisoCorrecao + "\n\n" + texto;
            var id = await WhatsAppRepositorio.EnfileirarAsync(banco, s.Telefone, texto, "laudo", cab.PacienteId, atendimentoId, modelo?.Id, null, ct);
            var (ok, erro) = await Mensageiro.EnviarAgoraAsync(banco, id, null, http, ct);
            if (ok) enviados++; else erros.Add(erro ?? "não enviado");
        }
        if (erros.Count > 0)
            throw new RegraNegocioException($"Não foi possível enviar{(enviados > 0 ? " tudo" : "")}: {erros[0]} Nada foi marcado como entregue: envie de novo pela lista Para entregar.");
        await using (var con = await banco.AbrirAsync(ct))
        {
            await using var tx = await con.BeginTransactionAsync(ct);
            var ids = new List<long>();
            foreach (var (laudoId, assinadoEm) in vaiSair)
                if (await Repositorios.Sql.ScalarAsync<long?>(con, tx, """
                        SELECT id FROM econ.laudos WHERE id = @id AND ativo AND status = 'assinado' AND assinado_em IS NOT DISTINCT FROM @em FOR UPDATE
                        """, ct, ("id", laudoId), ("em", assinadoEm)) is { } id) ids.Add(id);
            foreach (var id in ids)
                await Repositorios.LaudoRepositorio.MudarSituacaoAsync(con, tx, id, Repositorios.StatusLaudo.Entregue, null, null, ct);
            await tx.CommitAsync(ct);
        }
        return comoPdf ? $"{enviados} {(enviados == 1 ? "laudo enviado" : "laudos enviados")} em PDF pelo WhatsApp para {Core.Dominio.WhatsApp.Mostrar(s.Telefone)}."
                       : $"Link do resultado enviado pelo WhatsApp para {Core.Dominio.WhatsApp.Mostrar(s.Telefone)} (válido {ValidadeDias} dias).";
    }

    private static async Task<List<(long Id, DateTime? AssinadoEm)>> AssinadosAsync(BancoEconcenter banco, long atendimentoId, CancellationToken ct)
    {
        await using var con = await banco.AbrirAsync(ct);
        await using var c = Repositorios.Sql.Cmd(con, """
            SELECT l.id, l.assinado_em FROM econ.laudos l JOIN econ.atendimento_exames ae ON ae.id = l.atendimento_exame_id AND ae.ativo
             WHERE ae.atendimento_id = @a AND l.ativo AND l.status = 'assinado' ORDER BY l.id
            """, ("a", atendimentoId));
        await using var r = await c.ExecuteReaderAsync(ct);
        var l = new List<(long, DateTime?)>();
        while (await r.ReadAsync(ct)) l.Add((r.GetInt64(0), r.IsDBNull(1) ? null : r.GetDateTime(1)));
        return l;
    }

    /// <summary>Tira o link do ar (na nuvem e no banco).</summary>
    public static async Task RevogarLinkAsync(BancoEconcenter banco, long atendimentoId, HttpClient? http = null, CancellationToken ct = default)
    {
        if (await LinksRepositorio.UltimoAsync(banco, atendimentoId, ct) is not { } l) return;
        var (nuvem, _) = await ConfigNuvem.LerAsync(banco, ct);
        var token = l.Url.Split('/').Last();
        if (nuvem.Pronta) await new ClienteNuvem(nuvem, http).RevogarAsync(token, ct);
        await LinksRepositorio.RevogarAsync(banco, l.Id, ct);
    }

    /// <summary>Algum laudo do atendimento foi reaberto ou (re)assinado depois de o link ser criado: os PDFs publicados podem ser os antigos.</summary>
    private static async Task<bool> LinkAnteriorAAssinaturaAsync(BancoEconcenter banco, long linkId, long atendimentoId, CancellationToken ct)
    {
        await using var con = await banco.AbrirAsync(ct);
        return await Repositorios.Sql.ScalarAsync<bool>(con, null, """
            SELECT EXISTS (SELECT 1 FROM econ.links_paciente k
                             JOIN econ.atendimento_exames ae ON ae.atendimento_id = k.atendimento_id AND ae.ativo
                             JOIN econ.laudos l ON l.atendimento_exame_id = ae.id AND l.ativo
                            WHERE k.id = @k AND k.atendimento_id = @a
                              AND (l.assinado_em > k.criado_em
                                   OR EXISTS (SELECT 1 FROM econ.laudo_transicoes t WHERE t.laudo_id = l.id AND t.em > k.criado_em AND t.para <> 'entregue')))
            """, ct, ("k", linkId), ("a", atendimentoId));
    }

    /// <summary>
    /// Depois da assinatura: guarda na pasta do servidor. O resultado só vai ao paciente quando alguém confere e clica em enviar.
    /// Problemas aqui não desfazem a assinatura: voltam como aviso.
    /// </summary>
    public static async Task<string?> AposAssinarAsync(BancoEconcenter banco, string? pastaBase, long atendimentoId, CancellationToken ct = default)
    {
        var avisos = new List<string>();
        if (!string.IsNullOrWhiteSpace(pastaBase))
        {
            try { await GuardarNaPastaAsync(banco, pastaBase, atendimentoId, ct); }
            catch (RegraNegocioException ex) { avisos.Add(ex.Message); }
        }
        var (drive, _) = await Drive.GoogleDrive.ConfigAsync(banco, ct);
        if (drive.Conectado && drive.CopiarLaudos)
        {
            try
            {
                var cab = (await LaudoRepositorio.CabecalhoAsync(banco, atendimentoId, ct))!;
                var g = new Drive.GoogleDrive(drive);
                foreach (var (_, nome, pdf) in await GerarPdfsAsync(banco, atendimentoId, ct))
                {
                    using var ms = new MemoryStream(pdf);
                    await g.EnviarAsync(ms, nome, "application/pdf",
                        Drive.GoogleDrive.PastasDoLaudo(drive.Organizacao, cab.PacienteNome, cab.DataHora, Path.GetFileNameWithoutExtension(nome).Replace("Laudo ", "")), ct);
                }
            }
            catch (RegraNegocioException ex) { avisos.Add("Google Drive: " + ex.Message); }
        }
        return avisos.Count == 0 ? null : string.Join(" ", avisos);
    }
}
