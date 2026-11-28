using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using DuoNutri.Core;
using DuoNutri.Infra.Data;
using DuoNutri.Infra.Pagamentos;
using DuoNutri.Infra.Services;

namespace DuoNutri.Api.Endpoints;

public record FreteRequest(List<CheckoutItem> Itens);

public static class CheckoutEndpoints
{
    public static void MapCheckout(this WebApplication app)
    {
        var g = app.MapGroup("/store").AllowAnonymous();

        g.MapGet("/config", (IOptions<MercadoPagoOptions> mp, IPaymentGateway gw) =>
            Results.Ok(new { mercadoPagoPublicKey = mp.Value.PublicKey, cartaoHabilitado = !string.IsNullOrWhiteSpace(mp.Value.PublicKey), gatewayFake = gw is FakePaymentGateway }));

        g.MapPost("/frete", async (FreteRequest r, AppDbContext db, CheckoutService s, CancellationToken ct) =>
        {
            var ids = r.Itens.Select(i => i.SkuId).ToList();
            var precos = await db.SkusVitrine.Where(v => ids.Contains(v.Id)).ToDictionaryAsync(v => v.Id, v => v.Preco, ct);
            var sub = r.Itens.Where(i => precos.ContainsKey(i.SkuId) && i.Qtd > 0).Sum(i => precos[i.SkuId] * i.Qtd);
            return Results.Ok(s.Cotar(Math.Round(sub, 2)));
        }).RequireRateLimiting("checkout");

        g.MapPost("/checkout", async (CheckoutRequest r, CheckoutService s, IBackgroundJobClient jobs, CancellationToken ct) =>
        {
            try
            {
                var res = await s.CriarAsync(r, ct);
                // Cartao aprovado na hora: processa agora (o webhook chegaria de qualquer forma; o job e idempotente).
                if (r.Pagamento.Metodo.Equals("cartao", StringComparison.OrdinalIgnoreCase) && res.Status == StatusPedidoLoja.AguardandoPagamento)
                    jobs.Schedule<CheckoutJobs>(j => j.ConfirmarPorNumero(res.Numero, default), TimeSpan.FromSeconds(2));
                return Results.Ok(res);
            }
            catch (EstoqueInsuficienteException e) { return Results.Conflict(new { erro = e.Message }); }
            catch (PagamentoException e) { return Results.Json(new { erro = e.Message }, statusCode: 502); }
            catch (ArgumentException e) { return Results.BadRequest(new { erro = e.Message }); }
        }).RequireRateLimiting("checkout");

        g.MapGet("/pedidos/{numero}", async (string numero, string token, CheckoutService s, CancellationToken ct) =>
            await s.ObterPublicoAsync(numero, token, ct) is { } p ? Results.Ok(p) : Results.NotFound()).RequireRateLimiting("checkout");

        // Webhook do Mercado Pago. O estado real do pagamento e sempre consultado na API do MP pelo job.
        app.MapPost("/webhooks/mercadopago", async (HttpRequest req, IOptions<MercadoPagoOptions> mp, IBackgroundJobClient jobs, IWebHostEnvironment env, ILogger<MercadoPagoOptions> log) =>
        {
            string? dataId = req.Query["data.id"];
            if (dataId is null)
            {
                try { using var doc = await System.Text.Json.JsonDocument.ParseAsync(req.Body); dataId = doc.RootElement.GetProperty("data").GetProperty("id").ToString(); }
                catch { /* corpo invalido */ }
            }
            var segredo = mp.Value.WebhookSecret;
            if (string.IsNullOrWhiteSpace(segredo))
            {
                if (!env.IsDevelopment()) { log.LogWarning("Webhook MP recebido sem MercadoPago:WebhookSecret configurado; ignorado."); return Results.StatusCode(503); }
            }
            else if (!MercadoPagoGateway.AssinaturaValida(req.Headers["x-signature"], req.Headers["x-request-id"], dataId, segredo))
                return Results.Unauthorized();

            var tipo = (string?)req.Query["type"] ?? (string?)req.Query["topic"];
            if (dataId is not null && (tipo is null or "payment"))
                jobs.Enqueue<CheckoutJobs>(j => j.ConfirmarPagamento(dataId, default));
            return Results.Ok();
        }).AllowAnonymous();

        // So desenvolvimento com gateway fake: simula a aprovacao do Pix.
        g.MapPost("/dev/aprovar/{numero}", async (string numero, IPaymentGateway gw, IBackgroundJobClient jobs, IWebHostEnvironment env) =>
        {
            if (!env.IsDevelopment() || gw is not FakePaymentGateway fake) return Results.NotFound();
            var id = fake.IdPorReferencia(numero);
            if (id is null) return Results.NotFound();
            fake.Definir(id, StatusPagamento.Aprovado);
            jobs.Enqueue<CheckoutJobs>(j => j.ConfirmarPagamento(id, default));
            return Results.Accepted();
        });

        var adm = app.MapGroup("/admin/loja");
        adm.MapGet("/pedidos", async (AppDbContext db, CancellationToken ct) =>
            await db.PedidosLoja.AsNoTracking().OrderByDescending(p => p.CriadoEm).Take(200)
                .Select(p => new { p.Id, p.Numero, p.Status, p.MotivoStatus, p.Nome, p.Email, p.Total, p.Metodo, p.CriadoEm, p.PagoEm, p.BlingStatus, p.BlingErro }).ToListAsync(ct));
        adm.MapPost("/pedidos/{id:int}/reenviar-bling", (int id, IBackgroundJobClient jobs) =>
        {
            jobs.Enqueue<CheckoutJobs>(j => j.EnviarAoBling(id, default));
            return Results.Accepted();
        });
    }
}
