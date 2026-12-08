using System.Text.Json.Nodes;
using Econcenter.Core.Dominio;
using Econcenter.Dados.Repositorios;

namespace Econcenter.Dados.Marina;

/// <summary>
/// O que a tela Laudos manda para a Marina do canto (wwwroot/js/marina/tela.js), no formato do kit (Parte 07):
/// o laudo aberto (contexto) e a fila "A laudar hoje" (para "abre a Maria", "próximo paciente").
/// </summary>
public static class TelaKit
{
    /// <summary>Chave do kit para um exame de um atendimento: "AT-000451|Abdome total".</summary>
    public static string Chave(string atendimentoCodigo, string exame) => atendimentoCodigo + "|" + exame;

    /// <summary>"Maria das Dores Silva" → "Maria das" (como na fila da tela).</summary>
    public static string NomeCurto(string nome)
    {
        var p = nome.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return p.Length > 1 ? $"{p[0]} {p[1]}" : nome;
    }

    /// <summary>
    /// { key, L, exame, rotulo, exames } do laudo aberto; null quando a Marina não tem o que mexer
    /// (nenhum laudo, laudo de texto livre ou travado em outro computador).
    /// </summary>
    public static string? Contexto(string atendimentoCodigo, string pacienteNome, LaudoEdicao? laudo, IEnumerable<string> exames, bool travadoEmOutro)
    {
        if (laudo is null || !laudo.UsaEstrutura || travadoEmOutro) return null;
        return new JsonObject
        {
            ["key"] = Chave(atendimentoCodigo, laudo.Exame),
            ["L"] = TradutorKit.LaudoParaKit(laudo),
            ["exame"] = laudo.Exame,
            ["rotulo"] = NomeCurto(pacienteNome) + " · " + laudo.Exame,
            ["exames"] = new JsonArray([.. exames.Select(e => (JsonNode)JsonValue.Create(e)!)]),
            ["fechado"] = laudo.Fechado,
        }.ToJsonString();
    }

    /// <summary>A fila do dia: [{ code, nome, exames, status }] — status em minúsculas, como no banco.</summary>
    public static string Pacientes(IEnumerable<ItemFilaLaudo> fila) =>
        new JsonArray([.. fila.Where(f => f.Status is StatusAtendimento.Aguardando or StatusAtendimento.Atendendo or StatusAtendimento.Laudo)
            .Select(f => (JsonNode)new JsonObject
            {
                ["code"] = f.AtendimentoCodigo,
                ["nome"] = f.PacienteNome,
                ["exames"] = new JsonArray([.. f.Exames.Select(e => (JsonNode)JsonValue.Create(e)!)]),
                ["status"] = f.Status,
            })]).ToJsonString();
}
