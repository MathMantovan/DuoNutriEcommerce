using Hangfire;
using DuoNutri.Core;
using DuoNutri.Infra.Data;
using DuoNutri.Infra.Services;
using DuoNutri.Infra.Sync;
using static DuoNutri.Api.Endpoints.Resultados;

namespace DuoNutri.Api.Endpoints;

public record MovimentacaoRequest(int ProdutoId, TipoMovimentacao Tipo, decimal Quantidade, decimal? CustoUnitario,
    string? Observacao, bool AtualizarCusto, bool GerarLancamento = true);
public record MinimoRequest(int Minimo);
public record CustoRequest(decimal? Custo);

// Modulo Estoque: inventario sintetizado e movimentacoes. O Bling continua sendo o unico escritor de saldo;
// o que sai daqui sao comandos (ver CLAUDE.md, regra 1).
public static class EstoqueEndpoints
{
    public static void MapEstoque(this WebApplication app)
    {
        var g = app.MapGroup("/admin/estoque");

        g.MapGet("/saldos", async (bool? abaixoMinimo, string? busca, EstoqueService s, CancellationToken ct) =>
            Results.Ok(await s.ListarAsync(abaixoMinimo ?? false, busca, ct)));

        g.MapPut("/produtos/{id:int}/estoque-minimo", (int id, MinimoRequest r, EstoqueService s, CancellationToken ct) =>
            Seguro(async () => await s.DefinirEstoqueMinimoAsync(id, r.Minimo, ct) ? Results.NoContent() : Results.NotFound()));

        g.MapPut("/produtos/{id:int}/custo", (int id, CustoRequest r, EstoqueService s, CancellationToken ct) =>
            Seguro(async () => await s.DefinirCustoAsync(id, r.Custo, ct) ? Results.NoContent() : Results.NotFound()));

        g.MapGet("/movimentacoes", async (int? pagina, int? tamanho, MovimentacaoService s, CancellationToken ct) =>
            Results.Ok(await s.ListarAsync(pagina ?? 1, tamanho ?? 50, ct)));

        g.MapGet("/movimentacoes/modo", (MovimentacaoService s) => Results.Ok(new { somenteLeitura = s.ReadOnly }));

        g.MapPost("/movimentacoes", (MovimentacaoRequest r, MovimentacaoService s, IBackgroundJobClient jobs, HttpContext ctx, CancellationToken ct) =>
            Seguro(async () =>
            {
                var m = await s.CriarAsync(new NovaMovimentacao(r.ProdutoId, r.Tipo, r.Quantidade, r.CustoUnitario,
                    r.Observacao, r.AtualizarCusto, r.GerarLancamento), ctx.User.Usuario(), ct);
                // Somente leitura: salva, mas nao enfileira o envio ao Bling.
                if (!s.ReadOnly) jobs.Enqueue<SyncJobs>(j => j.EnviarMovimentacao(m.Id, default));
                return Results.Created($"/admin/estoque/movimentacoes/{m.Id}", new { m.Id, status = m.BlingSyncStatus, somenteLeitura = s.ReadOnly });
            }));

        g.MapPost("/movimentacoes/{id:int}/reenviar", async (int id, AppDbContext db, MovimentacaoService s, IBackgroundJobClient jobs) =>
        {
            var m = await db.Movimentacoes.FindAsync(id);
            if (m is null) return Results.NotFound();
            if (s.ReadOnly) return Results.Conflict(new { erro = "Modo somente leitura: nada e enviado ao Bling." });
            if (m.BlingSyncStatus == SyncStatus.Ok) return Results.Conflict(new { erro = "Movimentacao ja enviada." });
            jobs.Enqueue<SyncJobs>(j => j.EnviarMovimentacao(id, default));
            return Results.Accepted();
        });
    }
}
