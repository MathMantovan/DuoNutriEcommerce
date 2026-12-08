using Microsoft.EntityFrameworkCore;
using DuoNutri.Core;
using DuoNutri.Infra.Data;

namespace DuoNutri.Infra.Services;

public record EmbalagemItemLinha(int Id, string Nome, int Quantidade, decimal ValorUnitario, decimal ValorTotal);
public record EmbalagemEstoque(IReadOnlyList<EmbalagemItemLinha> Itens, decimal ValorTotal);

public record LancamentoDisponivel(int Id, DateOnly Data, string Descricao, decimal Valor);

public record NovaCompraItem(string Nome, int Quantidade, decimal ValorUnitario);
public record NovaCompra(int LancamentoId, IReadOnlyList<NovaCompraItem> Itens);

public record NovoUsoItem(int ItemId, int Quantidade);
public record NovoUso(DateOnly Data, IReadOnlyList<NovoUsoItem> Itens, string? Observacao);

public record PedidoDoDiaItem(string Nome, decimal Quantidade);
/// <summary>Pedido de um dia, para quem lanca o uso de embalagem ver o que saiu naquele dia.</summary>
public record PedidoDoDia(int Id, string? Numero, string Canal, string? Cliente, IReadOnlyList<PedidoDoDiaItem> Itens);

public record UsoItemLinha(int ItemId, string Nome, int Quantidade, decimal ValorUnitario, decimal Total);
public record UsoLinha(int Id, DateOnly Data, decimal Total, string CriadoPor, string? Observacao, IReadOnlyList<UsoItemLinha> Itens);

/// <summary>
/// Embalagem como estoque, nao como despesa do dia. A compra entra pelo caixa (lancamento da categoria
/// <see cref="CategoriaCompra"/>) e vira saldo; o uso diario baixa o saldo e e o unico custo que chega na
/// margem e no DRE. Por isso a categoria da compra fica fora das despesas operacionais do DRE: senao o
/// mesmo dinheiro apareceria duas vezes, igual ao que ja se evita com compra de mercadoria.
/// </summary>
public class EmbalagemService(AppDbContext db, TimeProvider clock)
{
    public const string CategoriaCompra = "Embalagens e Papelaria";

    // ---------------- Estoque ----------------

    public async Task<EmbalagemEstoque> EstoqueAsync(CancellationToken ct = default)
    {
        var itens = await db.EmbalagemItens.AsNoTracking().Where(i => i.Ativo).OrderBy(i => i.Nome)
            .Select(i => new EmbalagemItemLinha(i.Id, i.Nome, i.Quantidade, i.ValorUnitario, i.Quantidade * i.ValorUnitario))
            .ToListAsync(ct);
        return new EmbalagemEstoque(itens, itens.Sum(i => i.ValorTotal));
    }

    // ---------------- Compra ----------------

    /// <summary>Saidas pagas de embalagem que ainda nao foram repartidas em itens.</summary>
    public async Task<List<LancamentoDisponivel>> LancamentosDisponiveisAsync(CancellationToken ct = default)
    {
        var repartidos = db.EmbalagemCompras.Select(c => c.LancamentoId);
        return await db.Lancamentos.AsNoTracking()
            .Where(l => l.Tipo == TipoLancamento.Saida && l.Categoria!.Nome == CategoriaCompra
                        && l.Status != StatusLancamento.Cancelado && !repartidos.Contains(l.Id))
            .OrderByDescending(l => l.Data).ThenByDescending(l => l.Id).Take(50)
            .Select(l => new LancamentoDisponivel(l.Id, l.Data, l.Descricao, l.Valor))
            .ToListAsync(ct);
    }

    public async Task<EmbalagemCompra> RegistrarCompraAsync(NovaCompra n, string usuario, CancellationToken ct = default)
    {
        if (n.Itens.Count == 0) throw new ArgumentException("Informe ao menos um tipo de embalagem.");
        if (n.Itens.Any(i => string.IsNullOrWhiteSpace(i.Nome))) throw new ArgumentException("Todo item precisa de nome.");
        if (n.Itens.Any(i => i.Quantidade <= 0)) throw new ArgumentException("Quantidade deve ser maior que zero.");
        if (n.Itens.Any(i => i.ValorUnitario <= 0)) throw new ArgumentException("Valor unitario deve ser maior que zero.");

        var nomes = n.Itens.Select(i => i.Nome.Trim().ToLowerInvariant()).ToList();
        if (nomes.Distinct().Count() != nomes.Count) throw new ArgumentException("Ha tipos de embalagem repetidos na lista.");

        var lanc = await db.Lancamentos.Include(l => l.Categoria).FirstOrDefaultAsync(l => l.Id == n.LancamentoId, ct)
            ?? throw new ArgumentException("Lancamento nao encontrado.");
        if (lanc.Tipo != TipoLancamento.Saida) throw new ArgumentException("O lancamento precisa ser uma saida.");
        if (lanc.Categoria?.Nome != CategoriaCompra)
            throw new ArgumentException($"O lancamento precisa estar na categoria \"{CategoriaCompra}\".");
        if (await db.EmbalagemCompras.AnyAsync(c => c.LancamentoId == lanc.Id, ct))
            throw new InvalidOperationException("Este lancamento ja foi repartido em embalagens.");

        var total = n.Itens.Sum(i => i.Quantidade * i.ValorUnitario);
        if (total > lanc.Valor)
            throw new ArgumentException($"A soma dos itens ({total:N2}) passa do valor do lancamento ({lanc.Valor:N2}).");

        var agora = clock.GetUtcNow();
        var compra = new EmbalagemCompra { LancamentoId = lanc.Id, Data = lanc.Data, CriadoEm = agora, CriadoPor = usuario };

        var existentes = await db.EmbalagemItens.ToListAsync(ct);
        foreach (var i in n.Itens)
        {
            var nome = i.Nome.Trim();
            var item = existentes.FirstOrDefault(x => string.Equals(x.Nome, nome, StringComparison.OrdinalIgnoreCase));
            if (item is null)
            {
                item = new EmbalagemItem { Nome = nome, Quantidade = 0, ValorUnitario = 0, CriadoEm = agora };
                db.EmbalagemItens.Add(item);
                existentes.Add(item);
            }
            item.Ativo = true;
            // Custo medio ponderado: comprar mais caro nao reprecifica o que ja estava no estoque.
            var qtdNova = item.Quantidade + i.Quantidade;
            item.ValorUnitario = qtdNova == 0
                ? i.ValorUnitario
                : Math.Round(((item.Quantidade * item.ValorUnitario) + (i.Quantidade * i.ValorUnitario)) / qtdNova, 4);
            item.Quantidade = qtdNova;
            compra.Itens.Add(new EmbalagemCompraItem { Item = item, Quantidade = i.Quantidade, ValorUnitario = i.ValorUnitario });
        }

        db.EmbalagemCompras.Add(compra);
        await db.SaveChangesAsync(ct);
        return compra;
    }

    // ---------------- Uso ----------------

    public async Task<List<UsoLinha>> UsosAsync(DateOnly? de, DateOnly? ate, CancellationToken ct = default)
    {
        var q = db.EmbalagemUsos.AsNoTracking().Include(u => u.Itens).ThenInclude(i => i.Item).AsQueryable();
        if (de is { } d) q = q.Where(u => u.Data >= d);
        if (ate is { } a) q = q.Where(u => u.Data <= a);
        var usos = await q.OrderByDescending(u => u.Data).ThenByDescending(u => u.Id).Take(100).ToListAsync(ct);
        return usos.Select(u => new UsoLinha(
            u.Id, u.Data, u.Itens.Sum(i => i.Quantidade * i.ValorUnitario), u.CriadoPor, u.Observacao,
            u.Itens.Select(i => new UsoItemLinha(i.ItemId, i.Item?.Nome ?? "?", i.Quantidade, i.ValorUnitario,
                i.Quantidade * i.ValorUnitario)).ToList())).ToList();
    }

    public async Task<EmbalagemUso> RegistrarUsoAsync(NovoUso n, string usuario, CancellationToken ct = default)
    {
        var itens = n.Itens.Where(i => i.Quantidade > 0).ToList();
        if (itens.Count == 0) throw new ArgumentException("Informe a quantidade de ao menos um tipo de embalagem.");
        if (itens.Select(i => i.ItemId).Distinct().Count() != itens.Count)
            throw new ArgumentException("Ha tipos de embalagem repetidos na lista.");
        if (n.Data > Fuso.Hoje(clock.GetUtcNow())) throw new ArgumentException("A data do uso nao pode estar no futuro.");

        var ids = itens.Select(i => i.ItemId).ToList();
        var cadastrados = await db.EmbalagemItens.Where(x => ids.Contains(x.Id)).ToListAsync(ct);
        if (cadastrados.Count != ids.Count) throw new ArgumentException("Tipo de embalagem nao encontrado.");

        var semSaldo = itens
            .Select(i => (Item: cadastrados.First(x => x.Id == i.ItemId), i.Quantidade))
            .Where(x => x.Item.Quantidade < x.Quantidade).ToList();
        if (semSaldo.Count > 0)
            throw new ArgumentException("Saldo insuficiente: " + string.Join(", ",
                semSaldo.Select(x => $"{x.Item.Nome} (tem {x.Item.Quantidade}, pediu {x.Quantidade})")));

        var uso = new EmbalagemUso
        {
            Data = n.Data, CriadoEm = clock.GetUtcNow(), CriadoPor = usuario,
            Observacao = string.IsNullOrWhiteSpace(n.Observacao) ? null : n.Observacao.Trim(),
        };
        foreach (var i in itens)
        {
            var item = cadastrados.First(x => x.Id == i.ItemId);
            item.Quantidade -= i.Quantidade;
            // Valor congelado no uso: compra futura nao pode mudar o custo de um dia ja fechado.
            uso.Itens.Add(new EmbalagemUsoItem { ItemId = item.Id, Quantidade = i.Quantidade, ValorUnitario = item.ValorUnitario });
        }
        db.EmbalagemUsos.Add(uso);
        await db.SaveChangesAsync(ct);
        return uso;
    }

    /// <summary>Desfaz um lancamento de uso e devolve as unidades ao estoque.</summary>
    public async Task<bool> ExcluirUsoAsync(int id, CancellationToken ct = default)
    {
        var uso = await db.EmbalagemUsos.Include(u => u.Itens).FirstOrDefaultAsync(u => u.Id == id, ct);
        if (uso is null) return false;
        var ids = uso.Itens.Select(i => i.ItemId).ToList();
        var itens = await db.EmbalagemItens.Where(x => ids.Contains(x.Id)).ToListAsync(ct);
        foreach (var i in uso.Itens)
            if (itens.FirstOrDefault(x => x.Id == i.ItemId) is { } item) item.Quantidade += i.Quantidade;
        db.EmbalagemUsos.Remove(uso);
        await db.SaveChangesAsync(ct);
        return true;
    }

    // ---------------- Pedidos do dia ----------------

    /// <summary>
    /// Pedidos validos do dia, com cliente e itens. E o mesmo conjunto que a margem usa para dividir o custo de
    /// embalagem do dia (nao cancelados, no dia local), entao o que aparece aqui e o que recebe a cota.
    /// </summary>
    public async Task<List<PedidoDoDia>> PedidosDoDiaAsync(DateOnly dia, CancellationToken ct = default)
    {
        var pedidos = await db.Pedidos.AsNoTracking().Validos().NoPeriodo(new Periodo(dia, dia))
            .OrderBy(p => p.Data)
            .Select(p => new
            {
                p.Id, p.Numero, Canal = p.Canal != null ? p.Canal.Nome : "Sem canal", p.Cliente,
                Itens = p.Itens.Select(i => new { i.Sku, i.Descricao, i.Quantidade }).ToList(),
            })
            .ToListAsync(ct);

        return pedidos.Select(p => new PedidoDoDia(p.Id, p.Numero, p.Canal, p.Cliente,
            p.Itens.Select(i => new PedidoDoDiaItem(
                string.IsNullOrWhiteSpace(i.Descricao) ? i.Sku : i.Descricao.Trim(), i.Quantidade)).ToList())).ToList();
    }

    // ---------------- Custo para margem e DRE ----------------

    /// <summary>Custo de embalagem usado por dia no periodo. E isso que a margem rateia entre os pedidos do dia.</summary>
    public static Task<Dictionary<DateOnly, decimal>> CustoPorDiaAsync(AppDbContext db, Periodo per, CancellationToken ct = default) =>
        db.EmbalagemUsoItens.AsNoTracking()
            .Join(db.EmbalagemUsos.AsNoTracking().Where(u => u.Data >= per.De && u.Data <= per.Ate),
                i => i.UsoId, u => u.Id, (i, u) => new { u.Data, Total = i.Quantidade * i.ValorUnitario })
            .GroupBy(x => x.Data)
            .Select(g => new { g.Key, Total = g.Sum(x => x.Total) })
            .ToDictionaryAsync(x => x.Key, x => x.Total, ct);
}
