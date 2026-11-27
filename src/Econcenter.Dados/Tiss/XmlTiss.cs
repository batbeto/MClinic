using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Econcenter.Core.Dominio;
using Econcenter.Dados.Repositorios;

namespace Econcenter.Dados.Tiss;

/// <summary>Uma guia SP/SADT do lote, com o que vai no XML.</summary>
public sealed record GuiaTiss(string Codigo, string? NumeroOperadora, string? Senha, DateOnly? DataAutorizacao, string? Carteirinha,
                              DateTime DataHora, string? Solicitante, string? SolicitanteCrm, string? SolicitanteUf,
                              string? Tuss, string Exame, decimal Valor);

/// <summary>O lote como a operadora recebe: cabeçalho (prestador, operadora, versão) e as guias.</summary>
public sealed record LoteTiss(string LoteCodigo, long LoteNumero, string Convenio, string? RegistroAns, string? CodigoPrestador, string VersaoTiss,
                              string? CnpjClinica, string NomeClinica, IReadOnlyList<GuiaTiss> Guias);

/// <summary>
/// Arquivo XML do lote no padrão TISS (mensagem ENVIO_LOTE_GUIAS com guias SP/SADT), em ISO-8859-1 e com o hash MD5 no epílogo.
/// O que falta no cadastro sai com o código de "não informado" do TISS (CNES 9999999, CBO 999999).
/// Antes de usar com uma operadora, passe o arquivo no validador TISS dela: cada operadora pode exigir campos a mais.
/// </summary>
public static class XmlTiss
{
    public static readonly XNamespace Ans = "http://www.ans.gov.br/padroes/tiss/schemas";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Código IBGE da UF (o TISS usa o número, não a sigla).</summary>
    private static readonly Dictionary<string, string> UfIbge = new()
    {
        ["RO"] = "11", ["AC"] = "12", ["AM"] = "13", ["RR"] = "14", ["PA"] = "15", ["AP"] = "16", ["TO"] = "17", ["MA"] = "21", ["PI"] = "22",
        ["CE"] = "23", ["RN"] = "24", ["PB"] = "25", ["PE"] = "26", ["AL"] = "27", ["SE"] = "28", ["BA"] = "29", ["MG"] = "31", ["ES"] = "32",
        ["RJ"] = "33", ["SP"] = "35", ["PR"] = "41", ["SC"] = "42", ["RS"] = "43", ["MS"] = "50", ["MT"] = "51", ["GO"] = "52", ["DF"] = "53",
    };

    /// <summary>O que impede gerar o arquivo (mostrado na tela antes de gerar).</summary>
    public static List<string> Pendencias(LoteTiss l)
    {
        var p = new List<string>();
        if (string.IsNullOrWhiteSpace(l.RegistroAns)) p.Add($"Falta o registro ANS da operadora no cadastro do convênio {l.Convenio}.");
        if (string.IsNullOrWhiteSpace(l.CodigoPrestador) && string.IsNullOrWhiteSpace(l.CnpjClinica))
            p.Add($"Falta o código da clínica na operadora (cadastro do convênio {l.Convenio}) ou o CNPJ da clínica (Configurações).");
        if (l.Guias.Count == 0) p.Add("O lote não tem guias.");
        foreach (var g in l.Guias)
        {
            if (string.IsNullOrWhiteSpace(g.Carteirinha)) p.Add($"Guia {g.Codigo}: falta o número da carteirinha.");
            if (string.IsNullOrWhiteSpace(g.Tuss)) p.Add($"Guia {g.Codigo}: falta o código TUSS de {g.Exame} (tabela de preços do convênio).");
        }
        return p;
    }

    public static byte[] Gerar(LoteTiss l, DateTime agora)
    {
        var pend = Pendencias(l);
        if (pend.Count > 0) throw new RegraNegocioException(string.Join(" ", pend));

        XElement E(string nome, params object?[] conteudo) => new(Ans + nome, conteudo.Where(c => c is not null));
        XElement? Opc(string nome, string? valor) => string.IsNullOrWhiteSpace(valor) ? null : E(nome, valor.Trim());
        static string Num(decimal v) => v.ToString("0.00", Inv);
        static string Digitos(string s) => new(s.Where(char.IsDigit).ToArray());

        var prestador = string.IsNullOrWhiteSpace(l.CodigoPrestador)
            ? E("cnpjContratado", Digitos(l.CnpjClinica!))
            : E("codigoPrestadorNaOperadora", l.CodigoPrestador!.Trim());

        var guias = l.Guias.Select(g =>
        {
            var data = DateOnly.FromDateTime(g.DataHora).ToString("yyyy-MM-dd", Inv);
            var uf = g.SolicitanteUf is { } u && UfIbge.TryGetValue(u, out var cod) ? cod : "24";
            return E("guiaSP-SADT",
                E("cabecalhoGuia", E("registroANS", l.RegistroAns!.Trim()), E("numeroGuiaPrestador", g.Codigo)),
                g.NumeroOperadora is null && g.Senha is null ? null : E("dadosAutorizacao",
                    Opc("numeroGuiaOperadora", g.NumeroOperadora),
                    E("dataAutorizacao", (g.DataAutorizacao ?? DateOnly.FromDateTime(g.DataHora)).ToString("yyyy-MM-dd", Inv)),
                    Opc("senha", g.Senha)),
                E("dadosBeneficiario", E("numeroCarteira", Digitos(g.Carteirinha!) is { Length: > 0 } c ? c : g.Carteirinha!.Trim()), E("atendimentoRN", "N")),
                E("dadosSolicitante",
                    E("contratadoSolicitante", new XElement(prestador)),
                    E("nomeContratadoSolicitante", l.NomeClinica),
                    E("profissionalSolicitante",
                        E("nomeProfissional", string.IsNullOrWhiteSpace(g.Solicitante) ? "NAO INFORMADO" : g.Solicitante.Trim()),
                        E("conselhoProfissional", "06"),
                        E("numeroConselhoProfissional", string.IsNullOrWhiteSpace(g.SolicitanteCrm) ? "0" : Digitos(g.SolicitanteCrm)),
                        E("UF", uf),
                        E("CBOS", "999999"))),
                E("dadosSolicitacao", E("dataSolicitacao", data), E("caraterAtendimento", "1")),
                E("dadosExecutante", E("contratadoExecutante", new XElement(prestador)), E("CNES", "9999999")),
                E("dadosAtendimento", E("tipoAtendimento", "05"), E("indicacaoAcidente", "9"), E("regimeAtendimento", "01")),
                E("procedimentosExecutados",
                    E("procedimentoExecutado",
                        E("sequencialItem", "1"),
                        E("dataExecucao", data),
                        E("horaInicial", g.DataHora.ToString("HH:mm:ss", Inv)),
                        E("procedimento", E("codigoTabela", "22"), E("codigoProcedimento", g.Tuss!.Trim()),
                            E("descricaoProcedimento", g.Exame.Length > 150 ? g.Exame[..150] : g.Exame)),
                        E("quantidadeExecutada", "1"),
                        E("reducaoAcrescimo", "1.00"),
                        E("valorUnitario", Num(g.Valor)),
                        E("valorTotal", Num(g.Valor)))),
                E("valorTotal", E("valorProcedimentos", Num(g.Valor)), E("valorTotalGeral", Num(g.Valor))));
        });

        var mensagem = E("mensagemTISS",
            new XAttribute(XNamespace.Xmlns + "ans", Ans),
            E("cabecalho",
                E("identificacaoTransacao",
                    E("tipoTransacao", "ENVIO_LOTE_GUIAS"),
                    E("sequencialTransacao", l.LoteNumero.ToString(Inv)),
                    E("dataRegistroTransacao", agora.ToString("yyyy-MM-dd", Inv)),
                    E("horaRegistroTransacao", agora.ToString("HH:mm:ss", Inv))),
                E("origem", E("identificacaoPrestador", new XElement(prestador))),
                E("destino", E("registroANS", l.RegistroAns!.Trim())),
                E("Padrao", l.VersaoTiss)),
            E("prestadorParaOperadora",
                E("loteGuias", E("numeroLote", l.LoteNumero.ToString(Inv)), E("guiasTISS", guias))));

        // Epílogo: MD5 de todos os valores do arquivo, na ordem, sem o próprio hash (regra do TISS)
        var conteudo = string.Concat(mensagem.DescendantNodes().OfType<XText>().Select(t => t.Value));
        var latin1 = Encoding.Latin1;
        var hash = Convert.ToHexString(MD5.HashData(latin1.GetBytes(conteudo))).ToLowerInvariant();
        mensagem.Add(E("epilogo", E("hash", hash)));

        using var ms = new MemoryStream();
        using (var w = XmlWriter.Create(ms, new XmlWriterSettings { Encoding = latin1, Indent = true }))
            new XDocument(new XDeclaration("1.0", "ISO-8859-1", null), mensagem).Save(w);
        return ms.ToArray();
    }

    /// <summary>Monta o lote a partir do banco (clínica, convênio e guias).</summary>
    public static async Task<LoteTiss> CarregarAsync(BancoEconcenter banco, long loteId, CancellationToken ct = default)
    {
        var (clinica, _) = await ClinicaRepositorio.ObterAsync(banco, ct);
        await using var con = await banco.AbrirAsync(ct);
        string codigo, convenio, versao;
        string? ans, prest;
        await using (var c = Sql.Cmd(con, """
            SELECT l.codigo, c.nome, c.registro_ans, c.codigo_prestador, coalesce(nullif(btrim(c.versao_tiss), ''), '4.01.00')
              FROM econ.lotes l JOIN econ.convenios c ON c.id = l.convenio_id WHERE l.id = @l
            """, ("l", loteId)))
        await using (var r = await c.ExecuteReaderAsync(ct))
        {
            if (!await r.ReadAsync(ct)) throw new RegraNegocioException("Lote não encontrado.");
            (codigo, convenio, ans, prest, versao) = (r.GetString(0), r.GetString(1), r.Texto(2), r.Texto(3), r.GetString(4));
        }
        var guias = new List<GuiaTiss>();
        await using (var c = Sql.Cmd(con, """
            SELECT g.codigo, g.numero_guia_operadora, g.senha, g.criado_em, g.carteirinha, a.data_hora, m.nome, m.crm, m.crm_uf,
                   g.codigo_tuss, coalesce(e.nome, ae.exame_avulso_nome, 'Exame'), g.valor
              FROM econ.guias g
              JOIN econ.atendimentos a ON a.id = g.atendimento_id
              LEFT JOIN econ.medicos m ON m.id = a.medico_solicitante_id
              LEFT JOIN econ.atendimento_exames ae ON ae.id = g.atendimento_exame_id
              LEFT JOIN econ.exames e ON e.id = ae.exame_id
             WHERE g.lote_id = @l AND g.ativo
             ORDER BY a.data_hora, g.id
            """, ("l", loteId)))
        await using (var r = await c.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
                guias.Add(new(r.GetString(0), r.Texto(1), r.Texto(2), DateOnly.FromDateTime(r.GetDateTime(3).ToLocalTime()), r.Texto(4),
                              r.GetDateTime(5).ToLocalTime(), r.Texto(6), r.Texto(7), r.Texto(8), r.Texto(9), r.GetString(10), r.GetDecimal(11)));
        return new(codigo, loteId, convenio, ans, prest, versao, clinica.Cnpj, clinica.Nome, guias);
    }
}
