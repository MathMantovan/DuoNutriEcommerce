using Microsoft.EntityFrameworkCore;
using DuoNutri.Infra.Bling;
using DuoNutri.Infra.Data;
using DuoNutri.Infra.Services;

namespace DuoNutri.Api.Endpoints;

// O shell do painel (menu, banner de Bling desconectado, faixa de alertas) nao pertence a modulo nenhum:
// ele envolve todos. Por isso estas duas rotas ficam na raiz, sem prefixo de modulo.
public static class ShellEndpoints
{
    public static void MapShell(this WebApplication app)
    {
        app.MapGet("/config", async (BlingTokenService tokens, AppDbContext db) =>
        {
            var estado = await db.SyncEstados.AsNoTracking().OrderBy(s => s.Recurso)
                .Select(s => new { s.Recurso, s.UltimaExecucaoOk, s.UltimoResumo }).ToListAsync();
            return Results.Ok(new { bling = await tokens.StatusAsync(), sincronizacoes = estado });
        });

        app.MapGet("/alertas", (AlertasService s, CancellationToken ct) => s.ListarAsync(ct));

        // Busca de produto por SKU/nome: Estoque e Vendas usam o mesmo seletor, entao o lookup e do shell
        // e nao de um modulo (assim o componente compartilhado nao precisa importar de dentro de um).
        app.MapGet("/produtos/busca", async (string? q, EstoqueService s, CancellationToken ct) =>
            Results.Ok(await s.BuscarProdutosAsync(q, ct)));
    }
}
