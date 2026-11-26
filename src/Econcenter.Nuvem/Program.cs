// =====================================================================
// Econcenter — Serviço na nuvem (Fase 6)
// Único pedaço fora da clínica. Não acessa o banco da clínica diretamente:
// o app da clínica envia o que for publicado (resultado do paciente) e busca
// o que chegou (respostas do WhatsApp).
//   • /paciente/{token}        → página do resultado (laudo PDF + imagens), link com validade
//   • /webhooks/whatsapp/{prov} → recebe confirmações/respostas (UAZAPI, Z-API, Meta oficial)
//   • /saude                    → monitoramento
// =====================================================================
var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.MapGet("/saude", () => Results.Ok(new { status = "ok", servico = "econcenter-nuvem", em = DateTimeOffset.UtcNow }));

app.MapGet("/paciente/{token}", (string token) =>
    // Fase 6: validar hash do token + validade, mostrar laudo assinado e imagens
    Results.Content("<h1>Resultado do exame</h1><p>Em construção.</p>", "text/html; charset=utf-8"));

app.MapPost("/webhooks/whatsapp/{provedor}", (string provedor) =>
    // Fase 6: validar assinatura do provedor, enfileirar resposta ("1 = confirmo", "2 = remarcar")
    provedor is "uazapi" or "zapi" or "meta" ? Results.Accepted() : Results.NotFound());

app.Run();

public partial class Program;
