using DuoNutri.Infra.Services;

namespace DuoNutri.Api.Endpoints;

// A visao geral e a unica tela que cruza modulos, por isso vive na raiz do painel e nao dentro de um deles.
public static class InicioEndpoints
{
    public static void MapInicio(this WebApplication app)
    {
        var g = app.MapGroup("/admin/inicio");

        g.MapGet("/resumo", async (DateOnly? de, DateOnly? ate, DashboardService s, CancellationToken ct) =>
            Results.Ok(await s.ResumoAsync(de, ate, ct)));

        g.MapGet("/serie", async (DateOnly? de, DateOnly? ate, string? agrupamento, DashboardService s, CancellationToken ct) =>
            Results.Ok(await s.SerieAsync(de, ate, agrupamento ?? "dia", ct)));

        g.MapGet("/top-produtos", async (DateOnly? de, DateOnly? ate, int? limite, DashboardService s, CancellationToken ct) =>
            Results.Ok(await s.TopProdutosAsync(de, ate, limite ?? 10, ct)));
    }
}
