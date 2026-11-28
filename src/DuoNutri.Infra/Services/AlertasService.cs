using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using DuoNutri.Core;
using DuoNutri.Infra.Bling;
using DuoNutri.Infra.Data;
using DuoNutri.Infra.Sync;

namespace DuoNutri.Infra.Services;

public enum Severidade { Info, Alerta, Erro }
public record Alerta(string Codigo, Severidade Severidade, string Mensagem, int Quantidade);

/// <summary>
/// Pontos onde o nosso banco e o Bling podem divergir. O Bling e o unico escritor de estoque; aqui so se aponta
/// o que ficou preso (envios com erro/atrasados, cache velho, saldo negativo) para alguem agir.
/// </summary>
public class AlertasService(AppDbContext db, IOptions<BlingOptions> options, TimeProvider clock)
{
    public async Task<List<Alerta>> ListarAsync(CancellationToken ct = default)
    {
        var agora = clock.GetUtcNow();
        var o = options.Value;
        var r = new List<Alerta>();
        void Add(string cod, Severidade s, string msg, int n) { if (n > 0) r.Add(new Alerta(cod, s, msg, n)); }

        Add("movimentacoes-erro", Severidade.Erro, "Movimentacoes de estoque com erro no envio ao Bling.",
            await db.Movimentacoes.CountAsync(m => m.BlingSyncStatus == SyncStatus.Erro, ct));
        if (!o.ReadOnly)
        {
            var limite = agora.AddMinutes(-30);
            Add("movimentacoes-atrasadas", Severidade.Alerta, "Movimentacoes pendentes ha mais de 30 min (fila do Bling parada ou SKU fora do piloto).",
                await db.Movimentacoes.CountAsync(m => m.BlingSyncStatus == SyncStatus.Pendente && m.CriadoEm < limite, ct));
        }
        Add("pedidos-loja-sem-bling", Severidade.Erro, "Pedidos da loja pagos que ainda nao chegaram ao Bling.",
            await db.PedidosLoja.CountAsync(p => p.Status == StatusPedidoLoja.Pago && p.BlingStatus != StatusBling.Ok && p.PagoEm < agora.AddMinutes(-15), ct));
        Add("sku-sem-bling", Severidade.Alerta, "SKUs criados no admin ainda sem vinculo com o Bling.",
            await db.Produtos.CountAsync(p => p.BlingId == null && p.Ativo && db.SkusVitrine.Any(s => s.ProdutoId == p.Id), ct));
        Add("saldo-negativo", Severidade.Alerta, "Produtos com saldo negativo no Bling.",
            await db.EstoqueSaldos.CountAsync(s => s.Saldo < 0, ct));

        var estoque = await db.SyncEstados.FindAsync([Recursos.Estoque], ct);
        if (!o.ReadOnly || estoque is not null)
        {
            var velho = estoque?.UltimaExecucaoOk is null || estoque.UltimaExecucaoOk < agora.AddMinutes(-45);
            if (velho && await db.Produtos.AnyAsync(p => p.BlingId != null, ct))
                r.Add(new Alerta("estoque-desatualizado", Severidade.Alerta, "Saldos do Bling nao sincronizam ha mais de 45 min; a loja pode estar vendendo com saldo velho.", 1));
        }
        return r;
    }
}
