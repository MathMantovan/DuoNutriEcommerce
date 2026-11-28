using Microsoft.Extensions.Logging;
using Hangfire;

namespace DuoNutri.Infra.Sync;

/// <summary>Jobs do Hangfire. Cada um nao roda em paralelo com ele mesmo.</summary>
public class SyncJobs(SyncService sync, Services.MovimentacaoService movs, Services.FinanceiroService financeiro, TimeProvider clock,
    Bling.BlingTokenService tokens, Microsoft.Extensions.Logging.ILogger<SyncJobs> log)
{
    [DisableConcurrentExecution(60 * 30)]
    [AutomaticRetry(Attempts = 2)]
    public async Task Canais(CancellationToken ct = default)
    {
        if (!await Conectado(ct)) return;
        await sync.SyncCanaisAsync(ct);
    }

    [DisableConcurrentExecution(60 * 30)]
    [AutomaticRetry(Attempts = 2)]
    public async Task Produtos(CancellationToken ct = default)
    {
        if (!await Conectado(ct)) return;
        await sync.SyncProdutosAsync(ct);
    }

    [DisableConcurrentExecution(60 * 30)]
    [AutomaticRetry(Attempts = 2)]
    public async Task Pedidos(CancellationToken ct = default)
    {
        if (!await Conectado(ct)) return;
        await sync.SyncPedidosAsync(ct);
        await financeiro.SincronizarLancamentosDePedidosAsync(Fuso.Hoje(clock.GetUtcNow()).AddDays(-100), ct);
    }

    [DisableConcurrentExecution(60 * 30)]
    [AutomaticRetry(Attempts = 2)]
    public async Task Estoque(CancellationToken ct = default)
    {
        if (!await Conectado(ct)) return;
        await sync.SyncEstoqueAsync(ct);
    }

    /// <summary>Envia uma movimentacao ao Bling (Fase 5). Retry automatico do Hangfire.</summary>
    [AutomaticRetry(Attempts = 5, DelaysInSeconds = [30, 120, 600, 1800, 3600])]
    public Task EnviarMovimentacao(int movimentacaoId, CancellationToken ct = default) =>
        movs.EnviarAoBlingAsync(movimentacaoId, ct);

    private async Task<bool> Conectado(CancellationToken ct)
    {
        if ((await tokens.StatusAsync(ct)).Conectado) return true;
        log.LogInformation("Sync ignorado: Bling nao conectado.");
        return false;
    }
}
