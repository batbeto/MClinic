using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace Econcenter.Nuvem;

/// <summary>O que o app da clínica busca: mensagem recebida ou mudança de status (entregue / lida / falhou).</summary>
public sealed record Evento(long Seq, string Tipo, string? Id, string? Telefone, string? Texto, string? Nome, DateTime Em, string? Status);

/// <summary>
/// Lê o aviso (webhook) de cada provedor e devolve no mesmo formato. Mensagens que a própria clínica mandou (fromMe)
/// e de grupos são ignoradas. Payloads desconhecidos viram lista vazia (o provedor recebe 200 e não fica reenviando).
/// </summary>
public static class WebhooksWhatsApp
{
    public static List<Evento> Ler(string provedor, JsonNode? corpo) => provedor switch
    {
        "meta" => Meta(corpo),
        "zapi" => Zapi(corpo),
        "uazapi" => Uazapi(corpo),
        _ => [],
    };

    private static string? S(JsonNode? n) => n is JsonValue v ? v.ToString() : null;
    private static bool B(JsonNode? n) => n is JsonValue v && (v.TryGetValue<bool>(out var b) ? b : string.Equals(v.ToString(), "true", StringComparison.OrdinalIgnoreCase));

    private static DateTime Quando(JsonNode? n)
    {
        if (n is JsonValue v && long.TryParse(v.ToString(), out var t))
            return (t > 100_000_000_000 ? DateTimeOffset.FromUnixTimeMilliseconds(t) : DateTimeOffset.FromUnixTimeSeconds(t)).UtcDateTime;
        return DateTime.UtcNow;
    }

    private static string Numero(string? chatOuNumero) => new((chatOuNumero ?? "").Split('@')[0].Where(char.IsDigit).ToArray());

    /// <summary>Meta (Cloud API): entry[].changes[].value.messages[] e .statuses[].</summary>
    private static List<Evento> Meta(JsonNode? corpo)
    {
        var l = new List<Evento>();
        foreach (var entry in corpo?["entry"] as JsonArray ?? [])
        foreach (var change in entry?["changes"] as JsonArray ?? [])
        {
            var v = change?["value"];
            var nome = S(v?["contacts"]?[0]?["profile"]?["name"]);
            foreach (var m in v?["messages"] as JsonArray ?? [])
            {
                var texto = S(m?["text"]?["body"]) ?? S(m?["button"]?["text"]) ?? S(m?["interactive"]?["button_reply"]?["title"])
                            ?? (S(m?["type"]) is { } t && t != "text" ? $"[{t}]" : null);
                l.Add(new(0, "mensagem", S(m?["id"]), Numero(S(m?["from"])), texto, nome, Quando(m?["timestamp"]), null));
            }
            foreach (var s in v?["statuses"] as JsonArray ?? [])
                l.Add(new(0, "status", S(s?["id"]), Numero(S(s?["recipient_id"])), null, null, Quando(s?["timestamp"]), S(s?["status"])));
        }
        return l;
    }

    /// <summary>Z-API: on-message-received ({phone, fromMe, text.message}) e MessageStatusCallback ({status, ids}).</summary>
    private static List<Evento> Zapi(JsonNode? c)
    {
        if (c is null) return [];
        if (S(c["type"]) == "MessageStatusCallback" || (c["ids"] is JsonArray && c["status"] is not null && c["text"] is null))
            return (c["ids"] as JsonArray ?? []).Select(id => new Evento(0, "status", S(id), Numero(S(c["phone"])), null, null, Quando(c["momment"]),
                S(c["status"])?.ToLowerInvariant() switch { "received" => "delivered", "read" or "read_by_me" => "read", "played" => "read", var x => x })).ToList();
        if (B(c["fromMe"]) || B(c["isGroup"])) return [];
        var texto = S(c["text"]?["message"]) ?? S(c["buttonsResponseMessage"]?["message"]) ?? S(c["listResponseMessage"]?["title"])
                    ?? (c["document"] is not null ? "[documento]" : c["image"] is not null ? "[imagem]" : c["audio"] is not null ? "[áudio]" : null);
        if (texto is null) return [];
        return [new(0, "mensagem", S(c["messageId"]), Numero(S(c["phone"])), texto, S(c["senderName"]) ?? S(c["chatName"]), Quando(c["momment"]), null)];
    }

    /// <summary>UAZAPI (v2): {EventType:"messages", message:{chatid, text, fromMe, messageid, senderName}} e "messages_update".</summary>
    private static List<Evento> Uazapi(JsonNode? c)
    {
        if (c is null) return [];
        var tipo = S(c["EventType"]) ?? S(c["event"]) ?? S(c["type"]);
        var m = c["message"] ?? c["data"];
        if (tipo is "messages_update" or "message_update")
        {
            var st = S(m?["status"]) ?? S(c["status"]);
            var id = S(m?["messageid"]) ?? S(m?["id"]) ?? S(c["messageid"]);
            return id is null || st is null ? [] : [new(0, "status", id, null, null, null, DateTime.UtcNow, st.ToLowerInvariant() switch
            {
                "delivered" or "delivery_ack" or "3" => "delivered", "read" or "4" or "played" => "read", var x => x,
            })];
        }
        if (m is null || B(m["fromMe"]) || B(m["isGroup"]) || (S(m["chatid"]) ?? "").Contains("@g.us")) return [];
        var texto = S(m["text"]) ?? S(m["content"]) ?? S(m["body"]) ?? (S(m["messageType"]) is { } mt ? $"[{mt}]" : null);
        if (texto is null) return [];
        return [new(0, "mensagem", S(m["messageid"]) ?? S(m["id"]), Numero(S(m["chatid"]) ?? S(m["sender"])), texto, S(m["senderName"]),
                    Quando(m["messageTimestamp"]), null)];
    }

    /// <summary>Confere o X-Hub-Signature-256 da Meta (HMAC-SHA256 do corpo com o App Secret).</summary>
    public static bool AssinaturaMetaValida(string? cabecalho, byte[] corpo, string? appSecret)
    {
        if (string.IsNullOrWhiteSpace(appSecret) || cabecalho is null || !cabecalho.StartsWith("sha256=", StringComparison.Ordinal)) return false;
        var esperado = HMACSHA256.HashData(Encoding.UTF8.GetBytes(appSecret), corpo);
        try { return CryptographicOperations.FixedTimeEquals(esperado, Convert.FromHexString(cabecalho[7..])); }
        catch (FormatException) { return false; }
    }

    /// <summary>Comparação em tempo constante (chaves de acesso).</summary>
    public static bool Igual(string? a, string? b) =>
        a is not null && b is not null && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));
}
