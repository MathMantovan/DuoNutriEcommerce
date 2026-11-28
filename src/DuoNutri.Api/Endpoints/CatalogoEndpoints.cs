using Hangfire;
using DuoNutri.Infra.Services;

namespace DuoNutri.Api.Endpoints;

public static class CatalogoEndpoints
{
    private static async Task<IResult> Seguro(Func<Task<IResult>> f)
    {
        try { return await f(); }
        catch (ArgumentException e) { return Results.BadRequest(new { erro = e.Message }); }
    }

    /// <summary>Admin (exige login pela politica padrao).</summary>
    public static void MapCatalogoAdmin(this WebApplication app)
    {
        var g = app.MapGroup("/admin/catalogo");
        g.MapGet("/produtos", (CatalogoService s, CancellationToken ct) => s.ListarAdminAsync(ct));
        g.MapGet("/produtos/{id:int}", async (int id, CatalogoService s, CancellationToken ct) =>
            await s.ObterAdminAsync(id, ct) is { } p ? Results.Ok(p) : Results.NotFound());
        g.MapPost("/produtos", (ProdutoInput i, CatalogoService s, CancellationToken ct) => Seguro(async () =>
        {
            var p = await s.CriarAsync(i, ct);
            return Results.Created($"/admin/catalogo/produtos/{p.Id}", p);
        }));
        g.MapPut("/produtos/{id:int}", (int id, ProdutoInput i, CatalogoService s, CancellationToken ct) => Seguro(async () =>
            await s.AtualizarAsync(id, i, ct) is { } p ? Results.Ok(p) : Results.NotFound()));
        g.MapPost("/produtos/{id:int}/skus", (int id, SkuInput i, CatalogoService s, IBackgroundJobClient jobs, CancellationToken ct) => Seguro(async () =>
        {
            var (sku, produto) = await s.CriarSkuAsync(id, i, ct);
            jobs.Enqueue<CatalogoJobs>(j => j.EnviarSku(produto.Id, default));
            return Results.Created($"/admin/catalogo/produtos/{id}", new { skuId = sku.Id, produtoId = produto.Id });
        }));
        g.MapPut("/skus/{skuId:int}", (int skuId, SkuAtualizacao a, CatalogoService s, CancellationToken ct) => Seguro(async () =>
            await s.AtualizarSkuAsync(skuId, a, ct) ? Results.NoContent() : Results.NotFound()));
        g.MapPost("/skus/{produtoId:int}/reenviar", (int produtoId, IBackgroundJobClient jobs) =>
        {
            jobs.Enqueue<CatalogoJobs>(j => j.EnviarSku(produtoId, default));
            return Results.Accepted();
        });
        g.MapPost("/produtos/{id:int}/imagens", (int id, ImagemInput i, CatalogoService s, CancellationToken ct) => Seguro(async () =>
            await s.AdicionarImagemAsync(id, i, ct) is { } img ? Results.Created($"/admin/catalogo/produtos/{id}", img) : Results.NotFound()));
        g.MapDelete("/imagens/{imagemId:int}", async (int imagemId, CatalogoService s, CancellationToken ct) =>
            await s.RemoverImagemAsync(imagemId, ct) ? Results.NoContent() : Results.NotFound());
        // Upload de arquivo: grava em Media:Pasta e devolve a URL publica (/media/...).
        g.MapPost("/upload", async (IFormFile arquivo, IConfiguration cfg) =>
        {
            var ext = Path.GetExtension(arquivo.FileName).ToLowerInvariant();
            if (ext is not (".jpg" or ".jpeg" or ".png" or ".webp")) return Results.BadRequest(new { erro = "Use jpg, png ou webp." });
            if (arquivo.Length > 5_000_000) return Results.BadRequest(new { erro = "Maximo 5 MB." });
            var pasta = cfg["Media:Pasta"] ?? "media";
            Directory.CreateDirectory(pasta);
            var nome = $"{Guid.NewGuid():N}{ext}";
            await using (var fs = File.Create(Path.Combine(pasta, nome))) await arquivo.CopyToAsync(fs);
            return Results.Ok(new { url = $"/media/{nome}" });
        }).DisableAntiforgery();
    }

    /// <summary>Publico (loja): somente produtos publicados.</summary>
    public static void MapCatalogoLoja(this WebApplication app)
    {
        var g = app.MapGroup("/store").AllowAnonymous();
        g.MapGet("/produtos", (string? categoria, CatalogoService s, CancellationToken ct) => s.ListarLojaAsync(categoria, ct));
        g.MapGet("/produtos/{slug}", async (string slug, CatalogoService s, CancellationToken ct) =>
            await s.ObterLojaAsync(slug, ct) is { } p ? Results.Ok(p) : Results.NotFound());
    }
}
