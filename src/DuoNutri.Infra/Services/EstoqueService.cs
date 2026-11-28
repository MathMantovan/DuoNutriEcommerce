using Microsoft.EntityFrameworkCore;
using DuoNutri.Core;
using DuoNutri.Infra.Data;

namespace DuoNutri.Infra.Services;

public record EstoqueLinha(int ProdutoId, string Sku, string Nome, decimal Saldo, int EstoqueMinimo,
    decimal MediaDiaria30d, decimal? DiasCobertura, bool AbaixoDoMinimo, decimal? PrecoCusto, DateTimeOffset? SaldoAtualizadoEm);

public record ProdutoBusca(int Id, string Sku, string Nome, decimal Saldo);

public class EstoqueService(AppDbContext db, TimeProvider clock)
{
    public async Task<List<EstoqueLinha>> ListarAsync(bool somenteAbaixoMinimo, string? busca, CancellationToken ct = default)
    {
        var ini = clock.GetUtcNow().AddDays(-30);
        var produtos = db.Produtos.AsNoTracking().Where(p => p.Ativo);
        if (!string.IsNullOrWhiteSpace(busca))
        {
            var b = busca.Trim().ToLower();
            produtos = produtos.Where(p => p.Sku.ToLower().Contains(b) || p.Nome.ToLower().Contains(b));
        }
        var lista = await produtos.OrderBy(p => p.Nome).ToListAsync(ct);
        var saldos = await db.EstoqueSaldos.AsNoTracking().ToDictionaryAsync(s => s.ProdutoId, ct);

        var vendas = await db.Pedidos.AsNoTracking().Validos().Where(p => p.Data >= ini)
            .SelectMany(p => p.Itens).Where(i => i.ProdutoId != null)
            .GroupBy(i => i.ProdutoId!.Value)
            .Select(g => new { Id = g.Key, Qtd = g.Sum(i => i.Quantidade) })
            .ToDictionaryAsync(x => x.Id, x => x.Qtd, ct);

        var linhas = lista.Select(p =>
        {
            saldos.TryGetValue(p.Id, out var s);
            var saldo = s?.Saldo ?? 0m;
            var media = Math.Round((vendas.GetValueOrDefault(p.Id)) / 30m, 3);
            return new EstoqueLinha(p.Id, p.Sku, p.Nome, saldo, p.EstoqueMinimo, media,
                Cobertura.Dias(saldo, media), p.EstoqueMinimo > 0 && saldo < p.EstoqueMinimo, p.PrecoCusto, s?.AtualizadoEm);
        });
        if (somenteAbaixoMinimo) linhas = linhas.Where(l => l.AbaixoDoMinimo);
        return linhas.ToList();
    }

    public async Task<List<ProdutoBusca>> BuscarProdutosAsync(string? termo, CancellationToken ct = default)
    {
        var q = db.Produtos.AsNoTracking().Where(p => p.Ativo);
        if (!string.IsNullOrWhiteSpace(termo))
        {
            var t = termo.Trim().ToLower();
            q = q.Where(p => p.Sku.ToLower().Contains(t) || p.Nome.ToLower().Contains(t));
        }
        var produtos = await q.OrderBy(p => p.Nome).Take(20).ToListAsync(ct);
        var ids = produtos.Select(p => p.Id).ToList();
        var saldos = await db.EstoqueSaldos.AsNoTracking().Where(s => ids.Contains(s.ProdutoId))
            .ToDictionaryAsync(s => s.ProdutoId, s => s.Saldo, ct);
        return produtos.Select(p => new ProdutoBusca(p.Id, p.Sku, p.Nome, saldos.GetValueOrDefault(p.Id))).ToList();
    }

    public async Task<bool> DefinirEstoqueMinimoAsync(int produtoId, int minimo, CancellationToken ct = default)
    {
        if (minimo < 0) throw new ArgumentException("Estoque minimo nao pode ser negativo.");
        var p = await db.Produtos.FindAsync([produtoId], ct);
        if (p is null) return false;
        p.EstoqueMinimo = minimo;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> DefinirCustoAsync(int produtoId, decimal? custo, CancellationToken ct = default)
    {
        if (custo is < 0) throw new ArgumentException("Custo nao pode ser negativo.");
        var p = await db.Produtos.FindAsync([produtoId], ct);
        if (p is null) return false;
        p.PrecoCusto = custo;
        await db.SaveChangesAsync(ct);
        return true;
    }
}
