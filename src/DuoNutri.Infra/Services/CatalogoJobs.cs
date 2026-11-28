using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using DuoNutri.Core;
using DuoNutri.Infra.Bling;
using DuoNutri.Infra.Data;

namespace DuoNutri.Infra.Services;

/// <summary>Envia ao Bling os SKUs criados no admin (POST /produtos).</summary>
public class CatalogoJobs(AppDbContext db, IBlingClient bling, IOptions<BlingOptions> options, TimeProvider clock, ILogger<CatalogoJobs> log)
{
    [AutomaticRetry(Attempts = 5, DelaysInSeconds = [30, 120, 600, 1800, 3600])]
    public async Task EnviarSku(int produtoId, CancellationToken ct = default)
    {
        var p = await db.Produtos.FindAsync([produtoId], ct);
        if (p is null || p.BlingId is not null) return;           // idempotente
        var v = await db.SkusVitrine.FirstOrDefaultAsync(s => s.ProdutoId == produtoId, ct);
        if (!options.Value.PodeEscrever(p.Sku))
        {
            p.StatusBling = StatusBling.Pendente; p.BlingErro = options.Value.ReadOnly ? "Modo somente leitura: SKU nao enviado ao Bling." : "SKU fora do piloto de escrita: nao enviado ao Bling.";
            await db.SaveChangesAsync(ct);
            return;
        }
        try
        {
            p.BlingId = await bling.CriarProdutoAsync(new BlingProdutoNovo(p.Sku, p.Nome, v?.Preco ?? 0m, p.Ean,
                p.PesoGramas, p.AlturaCm, p.LarguraCm, p.ComprimentoCm), ct);
            p.StatusBling = StatusBling.Ok; p.BlingErro = null; p.AtualizadoEm = clock.GetUtcNow();
            await db.SaveChangesAsync(ct);
            log.LogInformation("SKU {Sku} criado no Bling ({BlingId})", p.Sku, p.BlingId);
        }
        catch (BlingException e)
        {
            p.StatusBling = StatusBling.Erro; p.BlingErro = e.Message;
            await db.SaveChangesAsync(ct);
            throw;   // retry do Hangfire
        }
    }
}
