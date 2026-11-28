using Microsoft.EntityFrameworkCore;
using DuoNutri.Core;
using DuoNutri.Infra.Data;

namespace DuoNutri.Infra.Services;

public record ItemVendaDireta(int ProdutoId, decimal Quantidade, decimal ValorUnitario);

public record NovaVendaDireta(DateOnly? Data, string? Cliente, string? FormaPagamento, bool Pago,
    decimal Desconto, decimal Frete, string? Observacao, List<ItemVendaDireta> Itens);

public record VendaDiretaResultado(int PedidoId, List<int> MovimentacaoIds);

/// <summary>Venda por WhatsApp/balcao: nao existe no Bling. Cria pedido local, entrada no caixa e baixa de estoque.</summary>
public class VendaDiretaService(AppDbContext db, MovimentacaoService movs, TimeProvider clock)
{
    private const string CategoriaVenda = "Venda Direta / WhatsApp";

    public async Task<VendaDiretaResultado> CriarAsync(NovaVendaDireta v, string usuario, CancellationToken ct = default)
    {
        if (v.Itens.Count == 0) throw new ArgumentException("Informe ao menos um item.");
        if (v.Itens.Any(i => i.Quantidade <= 0 || i.ValorUnitario < 0)) throw new ArgumentException("Quantidade/valor invalidos.");
        if (v.Desconto < 0 || v.Frete < 0) throw new ArgumentException("Desconto/frete invalidos.");

        var ids = v.Itens.Select(i => i.ProdutoId).Distinct().ToList();
        var produtos = await db.Produtos.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        if (produtos.Count != ids.Count) throw new ArgumentException("Produto nao encontrado.");

        var canal = await db.Canais.FirstOrDefaultAsync(c => c.Nome == Canais.VendaDireta, ct)
                    ?? db.Canais.Add(new Canal { Nome = Canais.VendaDireta, Tipo = "direta" }).Entity;
        var dia = v.Data ?? Fuso.Hoje(clock.GetUtcNow());
        var totalProdutos = v.Itens.Sum(i => i.Quantidade * i.ValorUnitario);
        if (v.Desconto > totalProdutos) throw new ArgumentException("Desconto maior que o total.");

        var pedido = new Pedido
        {
            Origem = OrigemPedido.Local, Canal = canal, Data = Fuso.InicioDoDia(dia).AddHours(12),
            Situacao = "Concluido", TotalProdutos = totalProdutos, TotalDesconto = v.Desconto, TotalFrete = v.Frete,
            Total = totalProdutos - v.Desconto + v.Frete, Cliente = v.Cliente, FormaPagamento = v.FormaPagamento,
            SincronizadoEm = clock.GetUtcNow(),
        };
        foreach (var i in v.Itens)
            pedido.Itens.Add(new PedidoItem
            {
                ProdutoId = i.ProdutoId, Sku = produtos[i.ProdutoId].Sku, Descricao = produtos[i.ProdutoId].Nome,
                Quantidade = i.Quantidade, ValorUnitario = i.ValorUnitario, CustoUnitario = produtos[i.ProdutoId].PrecoCusto,
            });
        db.Pedidos.Add(pedido);
        await db.SaveChangesAsync(ct);
        pedido.Numero = $"VD-{pedido.Id}";

        var cat = await db.Categorias.FirstOrDefaultAsync(c => c.Nome == CategoriaVenda && c.Tipo == TipoLancamento.Entrada, ct)
                  ?? db.Categorias.Add(new Categoria { Nome = CategoriaVenda, Tipo = TipoLancamento.Entrada }).Entity;
        await db.SaveChangesAsync(ct);
        db.Lancamentos.Add(new Lancamento
        {
            Data = dia, CategoriaId = cat.Id, Tipo = TipoLancamento.Entrada,
            Descricao = $"Venda direta {pedido.Numero}", Contraparte = v.Cliente,
            Valor = totalProdutos - v.Desconto, Status = v.Pago ? StatusLancamento.Pago : StatusLancamento.Pendente,
            PedidoId = pedido.Id, Origem = OrigemLancamento.Pedido, Observacao = v.Observacao,
        });

        var movIds = new List<int>();
        foreach (var i in v.Itens)
        {
            var m = await movs.CriarAsync(new NovaMovimentacao(i.ProdutoId, TipoMovimentacao.Saida, i.Quantidade, null,
                $"Venda direta {pedido.Numero}"), usuario, ct);
            movIds.Add(m.Id);
        }
        await db.SaveChangesAsync(ct);
        return new VendaDiretaResultado(pedido.Id, movIds);
    }

    /// <summary>Cancela a venda: situacao, lancamento e estorno do estoque (entrada de volta).</summary>
    public async Task<List<int>> CancelarAsync(int pedidoId, string usuario, CancellationToken ct = default)
    {
        var p = await db.Pedidos.Include(x => x.Itens).FirstOrDefaultAsync(x => x.Id == pedidoId && x.Origem == OrigemPedido.Local, ct)
                ?? throw new ArgumentException("Venda direta nao encontrada.");
        if (Situacoes.EhCancelado(p.Situacao)) return [];
        p.Situacao = "Cancelado";
        foreach (var l in await db.Lancamentos.Where(l => l.PedidoId == p.Id).ToListAsync(ct))
            l.Status = StatusLancamento.Cancelado;

        var ids = new List<int>();
        foreach (var i in p.Itens.Where(i => i.ProdutoId != null))
        {
            var m = await movs.CriarAsync(new NovaMovimentacao(i.ProdutoId!.Value, TipoMovimentacao.Entrada, i.Quantidade, null,
                $"Cancelamento {p.Numero}"), usuario, ct);
            ids.Add(m.Id);
        }
        await db.SaveChangesAsync(ct);
        return ids;
    }
}
