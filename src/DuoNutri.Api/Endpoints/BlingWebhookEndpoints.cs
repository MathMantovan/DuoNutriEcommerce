using System.Security.Cryptography;
using System.Text;
using Hangfire;
using Microsoft.Extensions.Options;
using DuoNutri.Infra.Bling;
using DuoNutri.Infra.Services;
using DuoNutri.Infra.Sync;

namespace DuoNutri.Api.Endpoints;

public static class BlingWebhookEndpoints
{
    public static void MapBlingWebhook(this WebApplication app)
    {
        app.MapGet("/alertas", (AlertasService s, CancellationToken ct) => s.ListarAsync(ct));

        // Webhook do Bling (estoques/pedidos). Assinatura HMAC-SHA256 do corpo com o client secret no header
        // X-Bling-Signature-256 ("sha256=<hex>"). Formato do payload a confirmar com o primeiro evento real:
        // por isso qualquer evento valido apenas dispara o sync correspondente (que e idempotente).
        app.MapPost("/webhooks/bling", async (HttpRequest req, IOptions<BlingOptions> o, IBackgroundJobClient jobs, ILogger<BlingOptions> log) =>
        {
            using var ms = new MemoryStream();
            await req.Body.CopyToAsync(ms);
            var corpo = ms.ToArray();
            if (!AssinaturaValida(req.Headers["X-Bling-Signature-256"], corpo, o.Value.ClientSecret)) return Results.Unauthorized();
            var texto = Encoding.UTF8.GetString(corpo).ToLowerInvariant();
            if (texto.Contains("stock") || texto.Contains("estoque")) jobs.Enqueue<SyncJobs>(j => j.Estoque(default));
            else if (texto.Contains("order") || texto.Contains("pedido")) jobs.Enqueue<SyncJobs>(j => j.Pedidos(default));
            else log.LogInformation("Webhook do Bling ignorado (evento desconhecido).");
            return Results.Ok();
        }).AllowAnonymous();
    }

    public static bool AssinaturaValida(string? header, byte[] corpo, string segredo)
    {
        if (string.IsNullOrEmpty(header) || string.IsNullOrEmpty(segredo)) return false;
        var recebido = header.StartsWith("sha256=", StringComparison.OrdinalIgnoreCase) ? header[7..] : header;
        var esperado = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(segredo), corpo)).ToLowerInvariant();
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(esperado), Encoding.UTF8.GetBytes(recebido.ToLowerInvariant()));
    }
}
