using Microsoft.EntityFrameworkCore;
using DuoNutri.Core;
using DuoNutri.Infra.Data;

namespace DuoNutri.Infra.Services;

public record DreLinha(string Rotulo, decimal Valor, string? Nota = null);
public record Dre(Periodo Periodo, decimal ReceitaBruta, decimal FreteCobrado, decimal Reembolsos, decimal ReceitaLiquida,
    decimal Cmv, decimal LucroBruto, decimal TaxasEComissoes, decimal FreteLogistica, decimal Impostos, decimal Embalagem,
    decimal DespesasOperacionais, decimal ResultadoOperacional, decimal? MargemOperacionalPct, bool CmvIncompleto, int Pedidos,
    List<DreLinha> DespesasPorCategoria, List<string> Notas);

/// <summary>
/// DRE gerencial por COMPETENCIA (data do pedido). Fica separada do Resumo financeiro (CAIXA, por lancamento pago)
/// de proposito: o CMV vem do custo gravado em cada item vendido, e por isso as compras de estoque e os lancamentos
/// automaticos de taxas NAO entram nas despesas (senao o mesmo custo seria contado duas vezes).
/// </summary>
public class DreService(AppDbContext db)
{
    public async Task<Dre> GerarAsync(Periodo per, CancellationToken ct = default)
    {
        var pedidos = await db.Pedidos.AsNoTracking().Validos().NoPeriodo(per)
            .Select(p => new
            {
                p.Id, Bruta = p.TotalProdutos - p.TotalDesconto, p.TotalFrete,
                Fin = p.Financeiro,
                Itens = p.Itens.Select(i => new { i.Quantidade, Custo = i.CustoUnitario ?? (i.Produto != null ? i.Produto.PrecoCusto : null) }).ToList(),
            }).ToListAsync(ct);

        var bruta = pedidos.Sum(p => p.Bruta);
        var frete = pedidos.Sum(p => p.TotalFrete);
        var reembolsos = pedidos.Sum(p => p.Fin?.Reembolso ?? 0m);
        var cmv = pedidos.Sum(p => p.Itens.Sum(i => (i.Custo ?? 0m) * i.Quantidade));
        var incompleto = pedidos.Any(p => p.Itens.Count == 0 || p.Itens.Any(i => i.Custo == null));
        var taxas = pedidos.Sum(p => (p.Fin?.Comissao ?? 0m) + (p.Fin?.TaxaParcelamento ?? 0m) + (p.Fin?.Afiliados ?? 0m));
        var logistica = pedidos.Sum(p => (p.Fin?.TarifaEnvio ?? 0m) + (p.Fin?.CustoEnvio ?? 0m));
        var impostos = pedidos.Sum(p => p.Fin?.Impostos ?? 0m);
        // Embalagem entra pelo consumo do periodo, nao pela compra (que ja esta no caixa).
        var embalagem = (await EmbalagemService.CustoPorDiaAsync(db, per, ct)).Values.Sum();

        // Despesas operacionais = saidas pagas, exceto o que ja aparece em outra linha: compra de estoque (vira
        // CMV), compra de embalagem (vira a linha Embalagem pelo uso) e taxas automaticas de pedido (acima).
        var despesas = await db.Lancamentos.AsNoTracking()
            .Where(l => l.Tipo == TipoLancamento.Saida && l.Status == StatusLancamento.Pago && l.Data >= per.De && l.Data <= per.Ate
                        && l.Categoria!.Nome != "Compra de Mercadorias / Estoque"
                        && l.Categoria!.Nome != EmbalagemService.CategoriaCompra && l.Origem != OrigemLancamento.Pedido)
            .GroupBy(l => l.Categoria!.Nome).Select(g => new DreLinha(g.Key, g.Sum(x => x.Valor), null)).ToListAsync(ct);
        var opex = despesas.Sum(d => d.Valor);

        var liquida = bruta + frete - reembolsos;
        var lucroBruto = liquida - cmv;
        var resultado = lucroBruto - taxas - logistica - impostos - embalagem - opex;
        var notas = new List<string>
        {
            "Regime de competencia: considera a data do pedido, nao a do repasse do marketplace.",
            "CMV usa o custo gravado em cada item na venda; compras de estoque nao entram nas despesas para nao duplicar.",
            "Embalagem e o custo do que foi usado no periodo; a compra fica no caixa e fora das despesas operacionais.",
        };
        if (incompleto) notas.Add("Ha itens sem custo cadastrado: o CMV esta subestimado e o resultado, otimista.");
        if (pedidos.Any(p => p.Fin is null || p.Fin.Origem == OrigemFinanceiro.Estimado)) notas.Add("Parte das taxas e estimada (percentuais por canal), nao real.");

        return new Dre(per, bruta, frete, reembolsos, liquida, cmv, lucroBruto, taxas, logistica, impostos, embalagem, opex, resultado,
            liquida > 0 ? Math.Round(resultado / liquida, 4) : null, incompleto, pedidos.Count,
            despesas.OrderByDescending(d => d.Valor).ToList(), notas);
    }
}
