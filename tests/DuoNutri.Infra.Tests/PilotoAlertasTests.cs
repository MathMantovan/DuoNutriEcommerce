using DuoNutri.Api.Endpoints;
using DuoNutri.Core;
using DuoNutri.Infra.Bling;
using DuoNutri.Infra.Data;
using DuoNutri.Infra.Services;
using DuoNutri.Infra.Sync;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using System.Security.Cryptography;
using System.Text;
using Xunit;

namespace DuoNutri.Infra.Tests;

public class PilotoTests
{
    [Theory]
    [InlineData(true, new string[0], "A", false)]                 // somente leitura: nada escreve
    [InlineData(false, new string[0], "A", true)]                 // liberado, sem piloto: todos
    [InlineData(false, new[] { "A", "B" }, "a", true)]            // piloto (ignora caixa)
    [InlineData(false, new[] { "A", "B" }, "C", false)]           // fora do piloto
    [InlineData(true, new[] { "A" }, "A", false)]                 // ReadOnly manda mais que o piloto
    public void Regra_de_escrita(bool readOnly, string[] piloto, string sku, bool esperado) =>
        new BlingOptions { ReadOnly = readOnly, SkusPiloto = piloto }.PodeEscrever(sku).Should().Be(esperado);

    [Fact]
    public async Task Movimentacao_de_sku_fora_do_piloto_fica_pendente()
    {
        var db = Infra.NovoDb(); var bling = new ClienteBlingFake();
        var opts = Options.Create(new BlingOptions { ReadOnly = false, SkusPiloto = ["PILOTO"] });
        var sync = new SyncService(db, bling, opts, TimeProvider.System, Microsoft.Extensions.Logging.Abstractions.NullLogger<SyncService>.Instance);
        var svc = new MovimentacaoService(db, bling, sync, opts, TimeProvider.System, Microsoft.Extensions.Logging.Abstractions.NullLogger<MovimentacaoService>.Instance);
        var fora = new Produto { BlingId = 1, Sku = "OUTRO", Nome = "x" }; var dentro = new Produto { BlingId = 2, Sku = "PILOTO", Nome = "y" };
        db.Produtos.AddRange(fora, dentro); await db.SaveChangesAsync();
        var m1 = await svc.CriarAsync(new NovaMovimentacao(fora.Id, TipoMovimentacao.Entrada, 5, null, null), "a");
        var m2 = await svc.CriarAsync(new NovaMovimentacao(dentro.Id, TipoMovimentacao.Entrada, 5, null, null), "a");
        await svc.EnviarAoBlingAsync(m1.Id); await svc.EnviarAoBlingAsync(m2.Id);
        bling.Lancamentos.Should().ContainSingle().Which.produto.Should().Be(2);
        (await db.Movimentacoes.FindAsync(m1.Id))!.BlingSyncStatus.Should().Be(SyncStatus.Pendente);
        (await db.Movimentacoes.FindAsync(m2.Id))!.BlingSyncStatus.Should().Be(SyncStatus.Ok);
    }
}

public class AlertasTests
{
    private static (AppDbContext db, AlertasService s, RelogioMutavel rel) Novo(bool readOnly = false)
    {
        var db = Infra.NovoDb(); var rel = new RelogioMutavel(new DateTimeOffset(2026, 11, 28, 15, 0, 0, TimeSpan.Zero));
        return (db, new AlertasService(db, Options.Create(new BlingOptions { ReadOnly = readOnly }), rel), rel);
    }

    [Fact]
    public async Task Sem_problemas_nao_ha_alertas()
    {
        var (_, s, _) = Novo();
        (await s.ListarAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Aponta_envio_com_erro_pedido_preso_saldo_negativo_e_sync_atrasado()
    {
        var (db, s, rel) = Novo();
        var p = new Produto { BlingId = 9, Sku = "S", Nome = "n" };
        db.Produtos.Add(p); await db.SaveChangesAsync();
        db.Movimentacoes.Add(new Movimentacao { ProdutoId = p.Id, Tipo = TipoMovimentacao.Entrada, Quantidade = 1, BlingSyncStatus = SyncStatus.Erro, CriadoEm = rel.Agora });
        db.Movimentacoes.Add(new Movimentacao { ProdutoId = p.Id, Tipo = TipoMovimentacao.Entrada, Quantidade = 1, BlingSyncStatus = SyncStatus.Pendente, CriadoEm = rel.Agora.AddHours(-1) });
        db.PedidosLoja.Add(new PedidoLoja { Numero = "X1", Status = StatusPedidoLoja.Pago, BlingStatus = StatusBling.Erro, PagoEm = rel.Agora.AddHours(-1) });
        db.EstoqueSaldos.Add(new EstoqueSaldo { ProdutoId = p.Id, Saldo = -2 });
        db.SyncEstados.Add(new SyncEstado { Recurso = Recursos.Estoque, UltimaExecucaoOk = rel.Agora.AddHours(-2) });
        await db.SaveChangesAsync();
        var cods = (await s.ListarAsync()).Select(a => a.Codigo).ToList();
        cods.Should().Contain(["movimentacoes-erro", "movimentacoes-atrasadas", "pedidos-loja-sem-bling", "saldo-negativo", "estoque-desatualizado"]);
    }

    [Fact]
    public async Task Somente_leitura_nao_acusa_pendencias_como_atraso()
    {
        var (db, s, rel) = Novo(readOnly: true);
        var p = new Produto { BlingId = 9, Sku = "S", Nome = "n" };
        db.Produtos.Add(p); await db.SaveChangesAsync();
        db.Movimentacoes.Add(new Movimentacao { ProdutoId = p.Id, Tipo = TipoMovimentacao.Entrada, Quantidade = 1, BlingSyncStatus = SyncStatus.Pendente, CriadoEm = rel.Agora.AddHours(-5) });
        await db.SaveChangesAsync();
        (await s.ListarAsync()).Should().NotContain(a => a.Codigo == "movimentacoes-atrasadas");
    }
}

public class WebhookBlingTests
{
    private static string Assinar(string segredo, string corpo) =>
        "sha256=" + Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(segredo), Encoding.UTF8.GetBytes(corpo))).ToLowerInvariant();

    [Fact]
    public void Valida_assinatura_do_corpo()
    {
        var corpo = "{\"event\":\"stock.updated\"}"u8.ToArray();
        var h = Assinar("seg", Encoding.UTF8.GetString(corpo));
        BlingWebhookEndpoints.AssinaturaValida(h, corpo, "seg").Should().BeTrue();
        BlingWebhookEndpoints.AssinaturaValida(h, corpo, "outro").Should().BeFalse();
        BlingWebhookEndpoints.AssinaturaValida(h, "{}"u8.ToArray(), "seg").Should().BeFalse();
        BlingWebhookEndpoints.AssinaturaValida(null, corpo, "seg").Should().BeFalse();
        BlingWebhookEndpoints.AssinaturaValida(h, corpo, "").Should().BeFalse();
    }
}
