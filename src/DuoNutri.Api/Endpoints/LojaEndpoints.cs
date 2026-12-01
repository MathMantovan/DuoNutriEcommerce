using Hangfire;
using Microsoft.EntityFrameworkCore;
using DuoNutri.Infra.Data;
using DuoNutri.Infra.Services;
using static DuoNutri.Api.Endpoints.Resultados;

namespace DuoNutri.Api.Endpoints;

// Modulo Loja: a vitrine propria como produto. Catalogo, imagens e a fila do checkout proprio.
// SKU, saldo e NF-e seguem no Bling; aqui so se decide o que a loja mostra e por quanto.
public static class LojaEndpoints
{
    public static void MapLoja(this WebApplication app)
    {
        var g = app.MapGroup("/admin/loja");

        // --- Catalogo da vitrine ---
        g.MapGet("/produtos", (CatalogoService s, CancellationToken ct) => s.ListarAdminAsync(ct));

        g.MapGet("/produtos/{id:int}", async (int id, CatalogoService s, CancellationToken ct) =>
            await s.ObterAdminAsync(id, ct) is { } p ? Results.Ok(p) : Results.NotFound());

        g.MapPost("/produtos", (ProdutoInput i, CatalogoService s, CancellationToken ct) => Seguro(async () =>
        {
            var p = await s.CriarAsync(i, ct);
            return Results.Created($"/admin/loja/produtos/{p.Id}", p);
        }));

        g.MapPut("/produtos/{id:int}", (int id, ProdutoInput i, CatalogoService s, CancellationToken ct) => Seguro(async () =>
            await s.AtualizarAsync(id, i, ct) is { } p ? Results.Ok(p) : Results.NotFound()));

        g.MapPost("/produtos/{id:int}/skus", (int id, SkuInput i, CatalogoService s, IBackgroundJobClient jobs, CancellationToken ct) => Seguro(async () =>
        {
            var (sku, produto) = await s.CriarSkuAsync(id, i, ct);
            jobs.Enqueue<CatalogoJobs>(j => j.EnviarSku(produto.Id, default));
            return Results.Created($"/admin/loja/produtos/{id}", new { skuId = sku.Id, produtoId = produto.Id });
        }));

        // O inventario como a vitrine o ve: o que ja existe no Bling, marcado com quem ja esta publicado.
        g.MapGet("/inventario", async (string? q, CatalogoService s, CancellationToken ct) =>
            Results.Ok(await s.InventarioPublicavelAsync(q, ct)));

        // Caminho normal: publicar na vitrine algo que o Bling ja conhece. Nao cria SKU la.
        g.MapPost("/produtos/{id:int}/skus/vincular", (int id, VincularSkuInput i, CatalogoService s, CancellationToken ct) => Seguro(async () =>
        {
            var sku = await s.VincularSkuAsync(id, i, ct);
            return Results.Created($"/admin/loja/produtos/{id}", new { skuId = sku.Id, produtoId = sku.ProdutoId });
        }));

        g.MapPut("/skus/{skuId:int}", (int skuId, SkuAtualizacao a, CatalogoService s, CancellationToken ct) => Seguro(async () =>
            await s.AtualizarSkuAsync(skuId, a, ct) ? Results.NoContent() : Results.NotFound()));

        g.MapPost("/skus/{produtoId:int}/reenviar", (int produtoId, IBackgroundJobClient jobs) =>
        {
            jobs.Enqueue<CatalogoJobs>(j => j.EnviarSku(produtoId, default));
            return Results.Accepted();
        });

        g.MapPost("/produtos/{id:int}/imagens", (int id, ImagemInput i, CatalogoService s, CancellationToken ct) => Seguro(async () =>
            await s.AdicionarImagemAsync(id, i, ct) is { } img ? Results.Created($"/admin/loja/produtos/{id}", img) : Results.NotFound()));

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

        // --- Fila do checkout proprio: pagamento e envio do pedido ao Bling ---
        g.MapGet("/pedidos", async (AppDbContext db, CancellationToken ct) =>
            await db.PedidosLoja.AsNoTracking().OrderByDescending(p => p.CriadoEm).Take(200)
                .Select(p => new { p.Id, p.Numero, p.Status, p.MotivoStatus, p.Nome, p.Email, p.Total, p.Metodo, p.CriadoEm, p.PagoEm, p.BlingStatus, p.BlingErro }).ToListAsync(ct));

        g.MapPost("/pedidos/{id:int}/reenviar-bling", (int id, IBackgroundJobClient jobs) =>
        {
            jobs.Enqueue<CheckoutJobs>(j => j.EnviarAoBling(id, default));
            return Results.Accepted();
        });
    }
}
