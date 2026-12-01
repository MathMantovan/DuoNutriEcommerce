using Hangfire;
using Microsoft.EntityFrameworkCore;
using DuoNutri.Infra.Data;
using DuoNutri.Infra.Sync;

namespace DuoNutri.Api.Endpoints;

// Sistema e a sala de maquinas, nao um modulo de negocio: so se entra aqui para conectar, conferir se o sync
// rodou e destravar erro. O OAuth do Bling (/auth/bling/*) fica fora deste grupo de proposito: o link de
// redirecionamento esta registrado no app do Bling e em docs/DEPLOY.md.
public static class SistemaEndpoints
{
    public static void MapSistema(this WebApplication app)
    {
        var g = app.MapGroup("/admin/sistema");

        g.MapPost("/sync/{recurso}", (string recurso, IBackgroundJobClient jobs) =>
        {
            var r = recurso.ToLowerInvariant();
            if (r == "tudo")
            {
                // Ordem importa: canais/produtos antes de pedidos/estoque.
                var a = jobs.Enqueue<SyncJobs>(j => j.Canais(default));
                var b = jobs.ContinueJobWith<SyncJobs>(a, j => j.Produtos(default));
                var c = jobs.ContinueJobWith<SyncJobs>(b, j => j.Pedidos(default));
                jobs.ContinueJobWith<SyncJobs>(c, j => j.Estoque(default));
                return Results.Accepted(value: new { enfileirado = Recursos.Todos });
            }
            switch (r)
            {
                case Recursos.Canais: jobs.Enqueue<SyncJobs>(j => j.Canais(default)); break;
                case Recursos.Produtos: jobs.Enqueue<SyncJobs>(j => j.Produtos(default)); break;
                case Recursos.Pedidos: jobs.Enqueue<SyncJobs>(j => j.Pedidos(default)); break;
                case Recursos.Estoque: jobs.Enqueue<SyncJobs>(j => j.Estoque(default)); break;
                default: return Results.BadRequest(new { erro = $"Recurso desconhecido: {recurso}" });
            }
            return Results.Accepted(value: new { enfileirado = new[] { r } });
        });

        g.MapGet("/sync/estado", async (AppDbContext db) =>
            Results.Ok(await db.SyncEstados.AsNoTracking().OrderBy(s => s.Recurso)
                .Select(s => new { s.Recurso, s.UltimaExecucaoOk, s.UltimoResumo }).ToListAsync()));
    }
}
