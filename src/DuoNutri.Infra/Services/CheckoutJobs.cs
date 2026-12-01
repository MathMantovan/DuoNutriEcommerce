using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using DuoNutri.Core;
using DuoNutri.Infra.Bling;
using DuoNutri.Infra.Data;
using DuoNutri.Infra.Email;
using DuoNutri.Infra.Pagamentos;
using DuoNutri.Infra.Sync;

namespace DuoNutri.Infra.Services;

public class CheckoutJobs(CheckoutService checkout, AppDbContext db, SyncService sync, IBlingClient bling, IPaymentGateway gateway,
    IEmailSender email, IOptions<BlingOptions> blingOpt, IBackgroundJobClient jobs, FinanceiroService financeiro, TimeProvider clock, ILogger<CheckoutJobs> log)
{
    /// <summary>Disparado pelo webhook do gateway (e pela consulta de status). Idempotente.</summary>
    [AutomaticRetry(Attempts = 5, DelaysInSeconds = [15, 60, 300, 900, 3600])]
    public async Task ConfirmarPagamento(string pagamentoId, CancellationToken ct = default)
    {
        var (res, id) = await checkout.ConfirmarPagamentoAsync(pagamentoId, ct);
        if (res == ResultadoConfirmacao.Pago && id is { } pid)
        {
            var pl = await db.PedidosLoja.AsNoTracking().FirstAsync(p => p.Id == pid, ct);
            if (pl.BlingStatus != StatusBling.Ok) jobs.Enqueue<CheckoutJobs>(j => j.EnviarAoBling(pid, default));
        }
    }

    /// <summary>Cartao: consulta o pagamento pelo numero do pedido (o id so e conhecido depois da criacao).</summary>
    [AutomaticRetry(Attempts = 3, DelaysInSeconds = [15, 60, 300])]
    public async Task ConfirmarPorNumero(string numero, CancellationToken ct = default)
    {
        var pagId = await db.PedidosLoja.AsNoTracking().Where(p => p.Numero == numero).Select(p => p.PagamentoId).FirstOrDefaultAsync(ct);
        if (pagId is not null) await ConfirmarPagamento(pagId, ct);
    }

    /// <summary>
    /// Re-checa o saldo real no Bling e cria o pedido de venda (Bling baixa estoque e emite NF-e).
    /// Sem saldo: estorna o pagamento automaticamente.
    /// </summary>
    [AutomaticRetry(Attempts = 5, DelaysInSeconds = [30, 120, 600, 1800, 3600])]
    public async Task EnviarAoBling(int pedidoLojaId, CancellationToken ct = default)
    {
        var pl = await db.PedidosLoja.Include(p => p.Itens).FirstOrDefaultAsync(p => p.Id == pedidoLojaId, ct);
        if (pl is null || pl.Status != StatusPedidoLoja.Pago || pl.BlingStatus == StatusBling.Ok) return;      // idempotente

        if (pl.Itens.Any(i => !blingOpt.Value.PodeEscrever(i.Codigo)))
        {
            pl.BlingStatus = StatusBling.Pendente;
            pl.BlingErro = blingOpt.Value.ReadOnly ? "Modo somente leitura: pedido nao enviado ao Bling." : "Pedido com SKU fora do piloto de escrita: nao enviado ao Bling.";
            await db.SaveChangesAsync(ct);
            return;
        }

        var produtos = await db.Produtos.Where(p => pl.Itens.Select(i => i.ProdutoId).Contains(p.Id)).ToListAsync(ct);
        if (produtos.Any(p => p.BlingId is null))
        {
            pl.BlingStatus = StatusBling.Erro; pl.BlingErro = "Ha SKU sem vinculo com o Bling (aguardando envio do cadastro).";
            await db.SaveChangesAsync(ct);
            throw new InvalidOperationException(pl.BlingErro);       // retry do Hangfire
        }

        try
        {
            // Checagem final de estoque no Bling (saldo real, sem reservas nossas).
            await sync.SyncEstoqueAsync(produtos.Select(p => p.Id).ToList(), ct);
            var saldos = await db.EstoqueSaldos.Where(s => produtos.Select(p => p.Id).Contains(s.ProdutoId)).ToDictionaryAsync(s => s.ProdutoId, s => s.Saldo, ct);
            var falta = pl.Itens.Where(i => saldos.GetValueOrDefault(i.ProdutoId) < i.Quantidade).ToList();
            if (falta.Count > 0)
            {
                await SemEstoqueAsync(pl, falta.Select(f => f.Codigo), ct);
                return;
            }

            // Loja do Bling do e-commerce proprio: a configurada ou, na falta, uma ativa vinculada ao canal Loja Propria.
            var lojaBling = blingOpt.Value.LojaProprioId ?? await db.Canais.Where(c => c.Nome == Canais.Loja)
                .SelectMany(c => c.LojasBling).OrderByDescending(l => l.Ativa).Select(l => (long?)l.BlingLojaId).FirstOrDefaultAsync(ct);
            var blingId = await bling.CriarPedidoVendaAsync(new BlingPedidoNovo(
                pl.Numero, (pl.PagoEm ?? clock.GetUtcNow()).UtcDateTime, lojaBling,
                new BlingContatoNovo(pl.Nome, pl.Documento, pl.Email, pl.Telefone, pl.Cep, pl.Logradouro, pl.NumeroEndereco, pl.Complemento, pl.Bairro, pl.Cidade, pl.Uf),
                pl.Itens.Select(i => new BlingItemNovo(produtos.First(p => p.Id == i.ProdutoId).BlingId, i.Codigo, i.Descricao, i.Quantidade, i.ValorUnitario)).ToList(),
                pl.Frete, 0m, $"Pedido da loja {pl.Numero} ({(pl.Metodo == MetodoPagamento.Pix ? "Pix" : "Cartao")})"), ct);

            pl.BlingStatus = StatusBling.Ok; pl.BlingErro = null;
            var pedido = pl.PedidoId is { } pid ? await db.Pedidos.FindAsync([pid], ct) : null;
            if (pedido is not null) pedido.BlingId = blingId;
            await db.SaveChangesAsync(ct);

            // O Bling ja baixou o estoque: atualiza o cache e so entao libera a reserva.
            await sync.SyncEstoqueAsync(produtos.Select(p => p.Id).ToList(), ct);
            await checkout.LiberarReservasAsync(pl.Id, StatusReserva.Liberada, ct);
            await financeiro.SincronizarLancamentosDePedidosAsync(Fuso.Hoje(clock.GetUtcNow()).AddDays(-1), ct);
            log.LogInformation("Pedido {Numero} enviado ao Bling ({BlingId})", pl.Numero, blingId);
        }
        catch (BlingException e)
        {
            pl.BlingStatus = StatusBling.Erro; pl.BlingErro = e.Message;
            await db.SaveChangesAsync(ct);
            throw;
        }
    }

    private async Task SemEstoqueAsync(PedidoLoja pl, IEnumerable<string> codigos, CancellationToken ct)
    {
        log.LogWarning("Pedido {Numero} sem estoque no Bling ({Skus}); estornando", pl.Numero, string.Join(",", codigos));
        if (pl.PagamentoId is not null) await gateway.ReembolsarAsync(pl.PagamentoId, ct);
        pl.Status = StatusPedidoLoja.Reembolsado; pl.MotivoStatus = "Item sem estoque; pagamento devolvido.";
        pl.BlingStatus = StatusBling.Erro; pl.BlingErro = "Sem estoque no Bling no momento da confirmacao.";
        if (pl.PedidoId is { } pid && await db.Pedidos.FindAsync([pid], ct) is { } pedido) pedido.Situacao = "Cancelado (sem estoque)";
        await checkout.LiberarReservasAsync(pl.Id, StatusReserva.Liberada, ct);
        await db.SaveChangesAsync(ct);
        await financeiro.SincronizarLancamentosDePedidosAsync(Fuso.Hoje(clock.GetUtcNow()).AddDays(-1), ct);
        await email.EnviarAsync(pl.Email, $"Pedido {pl.Numero}: item indisponivel", $"Ola, {pl.Nome}. Infelizmente um item do pedido {pl.Numero} acabou antes da confirmacao. O valor foi estornado integralmente.", ct);
    }

    [DisableConcurrentExecution(300)]
    public Task ExpirarReservas(CancellationToken ct = default) => checkout.ExpirarAsync(ct);
}
