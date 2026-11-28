using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using DuoNutri.Core;
using DuoNutri.Infra.Bling;
using DuoNutri.Infra.Data;
using DuoNutri.Infra.Sync;

namespace DuoNutri.Infra.Services;

public record NovaMovimentacao(int ProdutoId, TipoMovimentacao Tipo, decimal Quantidade, decimal? CustoUnitario,
    string? Observacao, bool AtualizarCusto = false, bool GerarLancamento = true);

public record MovimentacaoLista(int Id, int ProdutoId, string Sku, string Produto, TipoMovimentacao Tipo,
    decimal Quantidade, decimal? CustoUnitario, string? Observacao, DateTimeOffset CriadoEm, string CriadoPor,
    SyncStatus Status, string? Erro);

public class MovimentacaoService(AppDbContext db, IBlingClient bling, SyncService sync, IOptions<BlingOptions> options,
    TimeProvider clock, ILogger<MovimentacaoService> log)
{
    public bool ReadOnly => options.Value.ReadOnly;

    /// <summary>Grava localmente como pendente. O envio ao Bling e enfileirado pela API (EnviarAoBlingAsync).</summary>
    public async Task<Movimentacao> CriarAsync(NovaMovimentacao n, string usuario, CancellationToken ct = default)
    {
        if (n.Quantidade <= 0 && n.Tipo != TipoMovimentacao.Ajuste)
            throw new ArgumentException("Quantidade deve ser maior que zero.");
        if (n.Quantidade < 0) throw new ArgumentException("Quantidade nao pode ser negativa.");
        var produto = await db.Produtos.FindAsync([n.ProdutoId], ct)
            ?? throw new ArgumentException("Produto nao encontrado.");

        var m = new Movimentacao
        {
            ProdutoId = produto.Id, Tipo = n.Tipo, Quantidade = n.Quantidade, CustoUnitario = n.CustoUnitario,
            Observacao = n.Observacao, CriadoEm = clock.GetUtcNow(), CriadoPor = usuario,
            BlingSyncStatus = SyncStatus.Pendente,
        };
        db.Movimentacoes.Add(m);

        if (n.Tipo == TipoMovimentacao.Entrada && n.CustoUnitario is > 0)
        {
            if (n.AtualizarCusto) produto.PrecoCusto = n.CustoUnitario;
            if (n.GerarLancamento)
            {
                await db.SaveChangesAsync(ct);   // precisa do id da movimentacao
                var cat = await CategoriaAsync("Compra de Mercadorias / Estoque", TipoLancamento.Saida, ct);
                db.Lancamentos.Add(new Lancamento
                {
                    Data = Fuso.Hoje(clock.GetUtcNow()), CategoriaId = cat.Id, Tipo = TipoLancamento.Saida,
                    Descricao = $"Entrada de estoque: {produto.Nome} x {n.Quantidade:0.###}",
                    Valor = Math.Round(n.Quantidade * n.CustoUnitario.Value, 2),
                    Status = StatusLancamento.Pago, MovimentacaoId = m.Id, Origem = OrigemLancamento.Manual,
                    Observacao = "Gerado pela movimentacao de estoque",
                });
            }
        }
        await db.SaveChangesAsync(ct);
        return m;
    }

    /// <summary>Envia ao Bling (POST /estoques). Com BLING_READ_ONLY=true nao envia e mantem 'pendente'.</summary>
    public async Task EnviarAoBlingAsync(int movimentacaoId, CancellationToken ct = default)
    {
        if (options.Value.ReadOnly)
        {
            log.LogInformation("Modo somente leitura: movimentacao {Id} mantida como pendente.", movimentacaoId);
            return;
        }
        var m = await db.Movimentacoes.Include(x => x.Produto).FirstOrDefaultAsync(x => x.Id == movimentacaoId, ct);
        if (m is null || m.BlingSyncStatus == SyncStatus.Ok) return;
        if (!options.Value.PodeEscrever(m.Produto?.Sku))
        {
            log.LogInformation("SKU {Sku} fora do piloto de escrita: movimentacao {Id} mantida como pendente.", m.Produto?.Sku, movimentacaoId);
            return;
        }

        try
        {
            var blingId = m.Produto?.BlingId ?? throw new BlingException("Produto sem vinculo com o Bling.");
            var op = m.Tipo switch { TipoMovimentacao.Entrada => 'E', TipoMovimentacao.Saida => 'S', _ => 'B' };
            await bling.LancarEstoqueAsync(blingId, op, m.Quantidade, m.CustoUnitario, m.Observacao, ct);
            m.BlingSyncStatus = SyncStatus.Ok;
            m.BlingErro = null;
            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            m.BlingSyncStatus = SyncStatus.Erro;
            m.BlingErro = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
            await db.SaveChangesAsync(CancellationToken.None);
            log.LogWarning("Falha ao enviar movimentacao {Id} ao Bling: {Erro}", m.Id, m.BlingErro);
            throw;   // o Hangfire repete
        }

        try { await sync.SyncEstoqueAsync([m.ProdutoId], ct); }
        catch (Exception ex) { log.LogWarning(ex, "Movimentacao {Id} enviada, mas o re-sync do saldo falhou.", m.Id); }
    }

    public async Task<Pagina<MovimentacaoLista>> ListarAsync(int pagina, int tamanho, CancellationToken ct = default)
    {
        pagina = Math.Max(1, pagina); tamanho = Math.Clamp(tamanho, 1, 200);
        var q = db.Movimentacoes.AsNoTracking();
        var total = await q.CountAsync(ct);
        var itens = await q.OrderByDescending(m => m.CriadoEm).Skip((pagina - 1) * tamanho).Take(tamanho)
            .Select(m => new MovimentacaoLista(m.Id, m.ProdutoId, m.Produto!.Sku, m.Produto.Nome, m.Tipo, m.Quantidade,
                m.CustoUnitario, m.Observacao, m.CriadoEm, m.CriadoPor, m.BlingSyncStatus, m.BlingErro))
            .ToListAsync(ct);
        return new Pagina<MovimentacaoLista>(total, pagina, tamanho, itens);
    }

    private async Task<Categoria> CategoriaAsync(string nome, TipoLancamento tipo, CancellationToken ct) =>
        await db.Categorias.FirstOrDefaultAsync(c => c.Nome == nome && c.Tipo == tipo, ct)
        ?? db.Categorias.Add(new Categoria { Nome = nome, Tipo = tipo }).Entity;
}
