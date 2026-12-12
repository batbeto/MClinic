using System.Text.Json;
using System.Text.Json.Nodes;
using Econcenter.Core.Laudo;

namespace Econcenter.Dados.Marina;

/// <summary>Tipos de sugestão da Marina (os mesmos do MZ.aplicar do protótipo e do CHECK da V013).</summary>
public static class TipoProposta
{
    public const string Incluir = "incluir";
    public const string Trocar = "trocar";
    public const string Tirar = "tirar";
    public const string Normal = "normal";
    public const string IncluirEstrutura = "incluir_estrutura";
    public const string TirarEstrutura = "tirar_estrutura";
    public const string Restaurar = "restaurar";
    public const string Conclusao = "conclusao";
    public const string Mover = "mover";
    public const string TrocarPosicao = "trocar_pos";
    public const string MoverEstrutura = "mover_estrutura";
    public const string TrocarEstruturas = "trocar_estruturas";
    public const string OrdenarEstruturas = "ordenar_estruturas";
}

/// <summary>Situação da sugestão (V013). Decidida não volta: desfazer cria uma cópia pendente.</summary>
public static class SituacaoProposta
{
    public const string Pendente = "pendente";
    public const string Confirmada = "confirmada";
    public const string Rejeitada = "rejeitada";
    public const string Desfeita = "desfeita";
}

/// <summary>Onde a Doutora estava e como pediu (vai para o histórico).</summary>
public sealed record QuemPediu(string Onde = "pc", string Forma = "clique")
{
    public static readonly QuemPediu PcClique = new();
}

/// <summary>Uma linha de texto com campos de valor ({c1}…) e os valores já preenchidos.</summary>
public sealed record LinhaNova(string Texto, IReadOnlyList<CampoLaudo>? Campos = null, IReadOnlyDictionary<string, string?>? Valores = null)
{
    /// <summary>{"t": "...", "c": [campos], "v": {"c1": "..."}} — o mesmo formato do protótipo.</summary>
    public string ParaJson()
    {
        var o = new JsonObject
        {
            ["t"] = Texto,
            ["c"] = JsonNode.Parse(CampoLaudo.EscreverLista(Campos ?? [])),
            ["v"] = JsonSerializer.SerializeToNode(Valores ?? new Dictionary<string, string?>()),
        };
        return o.ToJsonString();
    }

    public static LinhaNova? DeJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        var o = JsonNode.Parse(json) as JsonObject;
        if (o is null) return null;
        var valores = o["v"] is JsonObject v ? v.ToDictionary(x => x.Key, x => x.Value?.GetValue<string>()) : new Dictionary<string, string?>();
        return new LinhaNova(o["t"]?.GetValue<string>() ?? "", CampoLaudo.LerLista(o["c"]?.ToJsonString()), valores);
    }

    public static string ListaParaJson(IEnumerable<LinhaNova> linhas) => "[" + string.Join(",", linhas.Select(l => l.ParaJson())) + "]";

    public static IReadOnlyList<LinhaNova>? ListaDeJson(string? json) =>
        string.IsNullOrWhiteSpace(json) ? null
        : (JsonNode.Parse(json) as JsonArray ?? []).Select(n => DeJson(n?.ToJsonString())).OfType<LinhaNova>().ToList();
}

/// <summary>
/// Sugestão da Marina. Aponta para ids estáveis (laudo_linhas.id / laudo_estruturas.id; Esp. técnica §12);
/// o número que a Doutora fala é traduzido em <see cref="PosicoesLaudo"/> no momento do pedido.
/// Mudança de lugar é sempre relativa a outro item (<see cref="Destino"/> + referência), nunca um número.
/// </summary>
public sealed record PropostaMarina
{
    public long Id { get; init; }
    public string Codigo { get; init; } = "";
    public long LaudoId { get; init; }
    public string Origem { get; init; } = "pc";
    public string Tipo { get; init; } = TipoProposta.Incluir;
    /// <summary>Nome da estrutura (apoio para ler e para criar uma estrutura nova).</summary>
    public string? Estrutura { get; init; }
    public long? EstruturaId { get; init; }
    public long? LinhaId { get; init; }
    /// <summary>mover: antes/depois desta linha; trocar_pos: troca com esta; incluir: entra depois desta.</summary>
    public long? RefLinhaId { get; init; }
    /// <summary>mover_estrutura: antes/depois desta; trocar_estruturas: troca com esta; incluir_estrutura: entra depois desta.</summary>
    public long? RefEstruturaId { get; init; }
    /// <summary>antes | apos | inicio | fim.</summary>
    public string? Destino { get; init; }
    /// <summary>ordenar_estruturas: ids das estruturas na ordem de antes.</summary>
    public IReadOnlyList<long>? Ordem { get; init; }
    public string? AlvoTexto { get; init; }
    /// <summary>incluir_estrutura: "inicio" para entrar no começo.</summary>
    public string? PosicaoApos { get; init; }
    public LinhaNova? Nova { get; init; }
    /// <summary>normal / restaurar: as linhas que a estrutura passa a ter.</summary>
    public IReadOnlyList<LinhaNova>? Linhas { get; init; }
    /// <summary>conclusão: trocar | acrescentar.</summary>
    public string? Modo { get; init; }
    public string? Falado { get; init; }
    public string Forma { get; init; } = "texto";
    public long? FraseId { get; init; }
    public bool TextoNovo { get; init; }
    public string Situacao { get; init; } = SituacaoProposta.Pendente;
    public bool Editada { get; init; }
    public int VersaoLinha { get; init; }

    /// <summary>Veio dos botões da Doutora (entra direto; desfazer só devolve o laudo, sem amarelo).</summary>
    public bool DoBotao => Forma == "clique";
}

/// <summary>Um passo do histórico da Marina (imutável).</summary>
public sealed record PassoMarina(long Id, string Acao, long? PropostaId, string? Estrutura, string? Texto, string Onde, string Forma, DateTime Em);

/// <summary>Um passo do histórico como a tela mostra: quem, quando, onde, como e o antes/depois.</summary>
public sealed record PassoDetalhado(long Id, string Acao, string? Estrutura, string? Texto, string Onde, string Forma, DateTime Em,
                                    string? Quem, string? Antes, string? Depois, string? Tipo, bool DoBotao = false)
{
    /// <summary>O "propor" de um botão da Doutora não aparece (o passo que conta é o que entrou direto).</summary>
    public bool Mostrar => !(DoBotao && Acao == "propor");

    public string AcaoTela => (Acao, DoBotao) switch
    {
        ("confirmar", true) => Tipo switch
        {
            TipoProposta.Incluir => "Incluiu (botão)", TipoProposta.Trocar => "Editou (botão)", TipoProposta.Tirar => "Tirou (botão)",
            TipoProposta.IncluirEstrutura => "Incluiu a estrutura (botão)", TipoProposta.Conclusao => "Mudou a conclusão (botão)",
            TipoProposta.Mover or TipoProposta.TrocarPosicao or TipoProposta.MoverEstrutura or TipoProposta.TrocarEstruturas => "Mudou de lugar (botão)",
            _ => "Fez pelo botão",
        },
        _ => AcaoSimples,
    };

    private string AcaoSimples => Acao switch
    {
        "propor" => "Sugeriu", "editar" => "Editou a sugestão", "confirmar" => "Confirmou", "rejeitar" => "Rejeitou", "desfazer" => "Desfez",
        "reabrir" => "Reabriu", "restaurar" => "Restaurou", "revisar" => "Revisão", "conflito" => "Não mexeu (mudou em outro aparelho)",
        "finalizar" => "Confirmou o exame", "imprimir" => "Imprimiu", "fila_impressao" => "Fila de impressão", _ => Acao,
    };

    public string OndeTela => (Onde switch { "celular" => "celular", "agenda" => "Agenda", _ => "PC" })
                              + (Forma switch { "voz" => " · voz", "clique" => " · botão", _ => " · digitado" });
}
