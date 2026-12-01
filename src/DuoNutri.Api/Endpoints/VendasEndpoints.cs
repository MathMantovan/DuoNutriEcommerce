using Hangfire;
using Microsoft.EntityFrameworkCore;
using DuoNutri.Core;
using DuoNutri.Infra.Data;
using DuoNutri.Infra.Services;
using DuoNutri.Infra.Sync;
using static DuoNutri.Api.Endpoints.Resultados;

namespace DuoNutri.Api.Endpoints;

public record TaxasRequest(decimal ComissaoPct, decimal TaxaFixa, decimal ImpostoPct, bool TaxaFixaPorItem = false);

// Modulo Vendas: o livro de pedidos de todos os canais, as vendas que nao existem no Bling (balcao/WhatsApp)
// e os parametros comerciais de cada canal. Quem le isso para apurar resultado e o modulo Financeiro.
public static class VendasEndpoints
{
    public static void MapVendas(this WebApplication app)
    {
        var g = app.MapGroup("/admin/vendas");

        g.MapGet("/pedidos", async (DateOnly? de, DateOnly? ate, int? canal, string? situacao, int? pagina, int? tamanho,
            DashboardService s, CancellationToken ct) =>
            Results.Ok(await s.PedidosAsync(de, ate, canal, situacao, pagina ?? 1, tamanho ?? 50, ct)));

        g.MapGet("/pedidos/situacoes", async (DashboardService s, CancellationToken ct) => Results.Ok(await s.SituacoesAsync(ct)));

        g.MapGet("/canais", async (AppDbContext db, CancellationToken ct) =>
            Results.Ok(await db.Canais.AsNoTracking().OrderBy(c => c.Nome)
                .Select(c => new
                {
                    c.Id, c.Nome, c.Tipo, importavel = c.Nome == "Mercado Livre" || c.Nome == "TikTok",
                    taxas = db.CanalTaxas.Where(t => t.CanalId == c.Id)
                        .Select(t => new { t.ComissaoPct, t.TaxaFixa, t.ImpostoPct, t.TaxaFixaPorItem }).FirstOrDefault(),
                }).ToListAsync(ct)));

        g.MapPut("/canais/{id:int}/taxas", async (int id, TaxasRequest r, AppDbContext db, CancellationToken ct) =>
        {
            if (r.ComissaoPct is < 0 or > 100 || r.ImpostoPct is < 0 or > 100 || r.TaxaFixa < 0)
                return Results.BadRequest(new { erro = "Percentuais devem estar entre 0 e 100." });
            if (!await db.Canais.AnyAsync(c => c.Id == id, ct)) return Results.NotFound();
            var t = await db.CanalTaxas.FindAsync([id], ct);
            if (t is null) { t = new CanalTaxas { CanalId = id }; db.CanalTaxas.Add(t); }
            t.ComissaoPct = r.ComissaoPct; t.TaxaFixa = r.TaxaFixa; t.ImpostoPct = r.ImpostoPct; t.TaxaFixaPorItem = r.TaxaFixaPorItem;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        g.MapPost("/diretas", (NovaVendaDireta v, VendaDiretaService s, MovimentacaoService mov, IBackgroundJobClient jobs,
            HttpContext ctx, CancellationToken ct) => Seguro(async () =>
        {
            var r = await s.CriarAsync(v, ctx.User.Usuario(), ct);
            if (!mov.ReadOnly) foreach (var id in r.MovimentacaoIds) jobs.Enqueue<SyncJobs>(j => j.EnviarMovimentacao(id, default));
            return Results.Created($"/admin/vendas/pedidos/{r.PedidoId}", r);
        }));

        g.MapPost("/diretas/{id:int}/cancelar", (int id, VendaDiretaService s, MovimentacaoService mov, IBackgroundJobClient jobs,
            HttpContext ctx, CancellationToken ct) => Seguro(async () =>
        {
            var movs = await s.CancelarAsync(id, ctx.User.Usuario(), ct);
            if (!mov.ReadOnly) foreach (var m in movs) jobs.Enqueue<SyncJobs>(j => j.EnviarMovimentacao(m, default));
            return Results.NoContent();
        }));
    }
}
