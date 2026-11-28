using Microsoft.EntityFrameworkCore;
using DuoNutri.Core;
using DuoNutri.Infra.Data;

namespace DuoNutri.Infra.Services;

public record ResumoCanal(int? CanalId, string Canal, decimal Faturamento, int Pedidos, decimal TicketMedio,
    decimal Itens, decimal Margem);

public record ResumoPeriodo(decimal Faturamento, int Pedidos, decimal TicketMedio, decimal Itens,
    decimal Margem, decimal? MargemPct, bool MargemIncompleta, string OrigemTaxas, List<ResumoCanal> PorCanal);

public record ResumoResposta(DateOnly De, DateOnly Ate, ResumoPeriodo Atual, ResumoPeriodo Anterior);

public record PontoSerie(string Periodo, string Canal, decimal Faturamento, int Pedidos);

public record TopProduto(int? ProdutoId, string Sku, string Nome, decimal Quantidade, decimal Receita);

public record PedidoLista(int Id, string? Numero, string? NumeroLoja, string Canal, DateTimeOffset Data,
    string Situacao, decimal Receita, decimal Total, string Origem, string? Cliente);

public record Pagina<T>(int Total, int PaginaAtual, int TamanhoPagina, List<T> Itens);

public record Venda(int Id, int? CanalId, string Canal, decimal Receita, decimal Qtd);

public class DashboardService(AppDbContext db, MargemService margens, TimeProvider clock)
{
    public async Task<ResumoResposta> ResumoAsync(DateOnly? de, DateOnly? ate, CancellationToken ct = default)
    {
        var p = Periodo.Normalizar(de, ate, clock);
        return new ResumoResposta(p.De, p.Ate, await ResumoPeriodoAsync(p, ct), await ResumoPeriodoAsync(p.Anterior(), ct));
    }

    private async Task<ResumoPeriodo> ResumoPeriodoAsync(Periodo per, CancellationToken ct)
    {
        var vendas = await db.Pedidos.AsNoTracking().Validos().NoPeriodo(per)
            .Select(x => new Venda(x.Id, x.CanalId, x.Canal != null ? x.Canal.Nome : "Sem canal",
                x.TotalProdutos - x.TotalDesconto, x.Itens.Sum(i => i.Quantidade)))
            .ToListAsync(ct);
        var margem = (await margens.CalcularPedidosAsync(per, ct)).ToDictionary(m => m.PedidoId);

        var porCanal = vendas.GroupBy(v => (v.CanalId, v.Canal))
            .Select(g =>
            {
                var fat = g.Sum(v => v.Receita);
                var n = g.Count();
                return new ResumoCanal(g.Key.CanalId, g.Key.Canal, fat, n, n == 0 ? 0 : Math.Round(fat / n, 2),
                    g.Sum(v => v.Qtd), g.Sum(v => margem[v.Id].Margem));
            })
            .OrderByDescending(c => c.Faturamento).ToList();

        var fatTotal = vendas.Sum(v => v.Receita);
        var m = MargemService.Agregar("total", null, margem.Values);
        return new ResumoPeriodo(fatTotal, vendas.Count, vendas.Count == 0 ? 0 : Math.Round(fatTotal / vendas.Count, 2),
            vendas.Sum(v => v.Qtd), m.Margem, m.MargemPct, m.Incompleta, m.Origem, porCanal);
    }

    public async Task<List<PontoSerie>> SerieAsync(DateOnly? de, DateOnly? ate, string agrupamento, CancellationToken ct = default)
    {
        var per = Periodo.Normalizar(de, ate, clock);
        var pedidos = await db.Pedidos.AsNoTracking().Validos().NoPeriodo(per)
            .Select(x => new { x.Data, Canal = x.Canal != null ? x.Canal.Nome : "Sem canal", Receita = x.TotalProdutos - x.TotalDesconto })
            .ToListAsync(ct);

        var semana = string.Equals(agrupamento, "semana", StringComparison.OrdinalIgnoreCase);
        DateOnly Chave(DateTimeOffset d)
        {
            var dia = Fuso.DiaDe(d);
            if (!semana) return dia;
            var dow = (int)dia.DayOfWeek;                    // semana comeca na segunda
            return dia.AddDays(-((dow + 6) % 7));
        }

        var pontos = pedidos.GroupBy(x => (Dia: Chave(x.Data), x.Canal))
            .Select(g => new PontoSerie(g.Key.Dia.ToString("yyyy-MM-dd"), g.Key.Canal, g.Sum(x => x.Receita), g.Count()))
            .OrderBy(p => p.Periodo).ThenBy(p => p.Canal).ToList();
        return pontos;
    }

    public async Task<List<TopProduto>> TopProdutosAsync(DateOnly? de, DateOnly? ate, int limite, CancellationToken ct = default)
    {
        var per = Periodo.Normalizar(de, ate, clock);
        var itens = await db.Pedidos.AsNoTracking().Validos().NoPeriodo(per)
            .SelectMany(p => p.Itens)
            .Select(i => new { i.ProdutoId, i.Sku, i.Descricao, i.Quantidade, Valor = i.Quantidade * i.ValorUnitario - i.Desconto })
            .ToListAsync(ct);
        return itens.GroupBy(i => i.ProdutoId?.ToString() ?? "sku:" + i.Sku)
            .Select(g => new TopProduto(g.First().ProdutoId, g.First().Sku, g.First().Descricao,
                g.Sum(i => i.Quantidade), g.Sum(i => i.Valor)))
            .OrderByDescending(t => t.Receita).Take(Math.Clamp(limite, 1, 100)).ToList();
    }

    public async Task<Pagina<PedidoLista>> PedidosAsync(DateOnly? de, DateOnly? ate, int? canalId, string? situacao,
        int pagina, int tamanho, CancellationToken ct = default)
    {
        var per = Periodo.Normalizar(de, ate, clock);
        var q = db.Pedidos.AsNoTracking().NoPeriodo(per);
        if (canalId is { } c) q = q.Where(p => p.CanalId == c);
        if (!string.IsNullOrWhiteSpace(situacao)) q = q.Where(p => p.Situacao == situacao);
        pagina = Math.Max(1, pagina); tamanho = Math.Clamp(tamanho, 1, 200);

        var total = await q.CountAsync(ct);
        var itens = await q.OrderByDescending(p => p.Data).ThenByDescending(p => p.Id)
            .Skip((pagina - 1) * tamanho).Take(tamanho)
            .Select(p => new PedidoLista(p.Id, p.Numero, p.NumeroLoja, p.Canal != null ? p.Canal.Nome : "Sem canal",
                p.Data, p.Situacao, p.TotalProdutos - p.TotalDesconto, p.Total, p.Origem.ToString(), p.Cliente))
            .ToListAsync(ct);
        return new Pagina<PedidoLista>(total, pagina, tamanho, itens);
    }

    public Task<List<string>> SituacoesAsync(CancellationToken ct = default) =>
        db.Pedidos.AsNoTracking().Select(p => p.Situacao).Distinct().OrderBy(s => s).ToListAsync(ct);
}
