using DuoNutri.Infra.Services;

namespace DuoNutri.Api.Endpoints;

// Vitrine publica. A administracao do catalogo fica no modulo Loja (/admin/loja/*).
public static class CatalogoEndpoints
{
    /// <summary>Publico (loja): somente produtos publicados.</summary>
    public static void MapCatalogoLoja(this WebApplication app)
    {
        var g = app.MapGroup("/store").AllowAnonymous();
        g.MapGet("/produtos", (string? categoria, CatalogoService s, CancellationToken ct) => s.ListarLojaAsync(categoria, ct));
        g.MapGet("/produtos/{slug}", async (string slug, CatalogoService s, CancellationToken ct) =>
            await s.ObterLojaAsync(slug, ct) is { } p ? Results.Ok(p) : Results.NotFound());
    }
}
