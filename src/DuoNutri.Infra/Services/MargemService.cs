using Microsoft.EntityFrameworkCore;
using DuoNutri.Core;
using DuoNutri.Infra.Data;

namespace DuoNutri.Infra.Services;

public record PedidoMargem(
    int PedidoId, string? Numero, int? CanalId, string Canal, DateOnly Dia,
    decimal Receita, decimal Taxas, decimal Custo, decimal Margem,
    bool Incompleta, bool Estimado,
    /// <summary>Parte de <paramref name="Taxas"/> que veio do rateio da embalagem do dia.</summary>
    decimal Embalagem,
    List<ItemMargem> Itens);

/// <summary>
/// Uma linha por pedido. Aqui <c>Taxas</c> vem SEM a embalagem, que ganha coluna propria: e a visao onde da
/// para ver que o custo de embalagem do dia foi dividido por igual entre os pedidos daquele dia.
/// </summary>
public record PedidoMargemLinha(
    int PedidoId, string? Numero, DateOnly Dia, string Canal,
    decimal Receita, decimal Taxas, decimal Embalagem, decimal Custo, decimal Margem, decimal? MargemPct,
    bool Incompleta, string Origem,
    /// <summary>Nome de cada item do pedido (o SKU quando a descricao vem vazia). A tela mostra isto no lugar do id.</summary>
    IReadOnlyList<string> Itens);

public record ItemMargem(int? ProdutoId, string Sku, string Nome, decimal Quantidade, decimal Valor, decimal? Custo = null);

public record MargemLinha(string Chave, int? Id, decimal Receita, decimal Taxas, decimal Custo, decimal Margem,
    decimal? MargemPct, bool Incompleta, string Origem);

public class MargemService(AppDbContext db)
{
    public async Task<List<PedidoMargem>> CalcularPedidosAsync(Periodo per, CancellationToken ct = default)
    {
        var pedidos = await db.Pedidos.AsNoTracking()
            .Validos().NoPeriodo(per)
            .Select(p => new
            {
                p.Id, p.Numero, p.CanalId, Canal = p.Canal != null ? p.Canal.Nome : "Sem canal", p.Data, p.Origem,
                Receita = p.TotalProdutos - p.TotalDesconto, Frete = p.TotalFrete,
                Fin = p.Financeiro,
                Itens = p.Itens.Select(i => new
                {
                    i.ProdutoId, i.Sku, i.Descricao, i.Quantidade,
                    Valor = i.Quantidade * i.ValorUnitario - i.Desconto,
                    Custo = i.CustoUnitario ?? (i.Produto != null ? i.Produto.PrecoCusto : null),
                }).ToList(),
            }).ToListAsync(ct);

        // Custo do que foi usado no dia, nao do que foi comprado: a compra ja entrou no caixa.
        var embalagemPorDia = await EmbalagemService.CustoPorDiaAsync(db, per, ct);

        var lista = new List<PedidoMargem>(pedidos.Count);
        foreach (var p in pedidos)
        {
            var dia = Fuso.DiaDe(p.Data);
            var embalagem = 0m;
            if (embalagemPorDia.TryGetValue(dia, out var custoDia))
            {
                var n = pedidos.Count(o => Fuso.DiaDe(o.Data) == dia);
                if (n > 0) embalagem = custoDia / n;
            }

            var f = p.Fin;
            var custoCompleto = p.Itens.Count > 0 && p.Itens.All(i => i.Custo != null);
            var custoMerc = p.Itens.Sum(i => (i.Custo ?? 0m) * i.Quantidade);
            var local = p.Origem == OrigemPedido.Local;
            var entrada = new MargemEntrada(
                p.Receita, f?.Comissao ?? 0, f?.TarifaEnvio ?? 0, f?.CustoEnvio ?? 0, f?.TaxaParcelamento ?? 0,
                f?.Impostos ?? 0, f?.Afiliados ?? 0, f?.Reembolso ?? 0, Math.Round(embalagem, 2),
                custoMerc, custoCompleto, f?.Origem ?? OrigemFinanceiro.Estimado, p.Frete);
            var r = MargemCalculator.Calcular(entrada);
            lista.Add(new PedidoMargem(p.Id, p.Numero, p.CanalId, p.Canal, dia, r.Receita, r.Taxas, r.Custo, r.Margem,
                r.Incompleta, Estimado: !local && (f is null || f.Origem == OrigemFinanceiro.Estimado),
                Math.Round(embalagem, 2),
                p.Itens.Select(i => new ItemMargem(i.ProdutoId, i.Sku, i.Descricao, i.Quantidade, i.Valor, i.Custo)).ToList()));
        }
        return lista;
    }

    public static MargemLinha Agregar(string chave, int? id, IEnumerable<PedidoMargem> pedidos)
    {
        var l = pedidos.ToList();
        var receita = l.Sum(p => p.Receita);
        var margem = l.Sum(p => p.Margem);
        var origem = l.Count == 0 ? "real" : l.All(p => p.Estimado) ? "estimado" : l.Any(p => p.Estimado) ? "misto" : "real";
        return new MargemLinha(chave, id, receita, l.Sum(p => p.Taxas), l.Sum(p => p.Custo), margem,
            receita > 0 ? Math.Round(margem / receita, 4) : null, l.Any(p => p.Incompleta), origem);
    }

    public async Task<List<MargemLinha>> PorCanalAsync(Periodo per, CancellationToken ct = default) =>
        (await CalcularPedidosAsync(per, ct))
        .GroupBy(p => (p.CanalId, p.Canal))
        .Select(g => Agregar(g.Key.Canal, g.Key.CanalId, g))
        .OrderByDescending(l => l.Receita).ToList();

    /// <summary>Uma linha por pedido, com a embalagem destacada do resto das taxas.</summary>
    public async Task<List<PedidoMargemLinha>> PorPedidoAsync(Periodo per, CancellationToken ct = default) =>
        (await CalcularPedidosAsync(per, ct))
        .Select(p => new PedidoMargemLinha(
            p.PedidoId, p.Numero, p.Dia, p.Canal, p.Receita, p.Taxas - p.Embalagem, p.Embalagem, p.Custo, p.Margem,
            p.Receita > 0 ? Math.Round(p.Margem / p.Receita, 4) : null,
            p.Incompleta, p.Estimado ? "estimado" : "real",
            p.Itens.Select(i => string.IsNullOrWhiteSpace(i.Nome) ? i.Sku : i.Nome.Trim()).ToList()))
        .OrderByDescending(p => p.Dia).ThenByDescending(p => p.Receita).ToList();

    /// <summary>Por produto: taxas do pedido rateadas pelo peso de cada item no pedido.</summary>
    public async Task<List<MargemLinha>> PorProdutoAsync(Periodo per, CancellationToken ct = default)
    {
        var custos = await db.Produtos.AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.PrecoCusto, ct);
        var acc = new Dictionary<string, (int? Id, string Nome, decimal Rec, decimal Tax, decimal Cus, bool Inc, int Est, int N)>();
        foreach (var p in await CalcularPedidosAsync(per, ct))
        {
            var total = p.Itens.Sum(i => i.Valor);
            foreach (var i in p.Itens)
            {
                var peso = total > 0 ? i.Valor / total : (p.Itens.Count > 0 ? 1m / p.Itens.Count : 0m);
                var chave = i.ProdutoId?.ToString() ?? $"sku:{i.Sku}";
                decimal? c = i.Custo ?? (i.ProdutoId is { } pid && custos.TryGetValue(pid, out var cc) ? cc : null);
                acc.TryGetValue(chave, out var a);
                acc[chave] = (i.ProdutoId, string.IsNullOrEmpty(i.Nome) ? i.Sku : i.Nome,
                    a.Rec + i.Valor, a.Tax + p.Taxas * peso, a.Cus + (c ?? 0m) * i.Quantidade,
                    a.Inc || c is null, a.Est + (p.Estimado ? 1 : 0), a.N + 1);
            }
        }
        return acc.Values.Select(a =>
        {
            var m = a.Rec - a.Tax - a.Cus;
            return new MargemLinha(a.Nome, a.Id, a.Rec, a.Tax, a.Cus, m,
                a.Rec > 0 ? Math.Round(m / a.Rec, 4) : null, a.Inc,
                a.Est == 0 ? "real" : a.Est == a.N ? "estimado" : "misto");
        }).OrderByDescending(l => l.Receita).ToList();
    }
}
