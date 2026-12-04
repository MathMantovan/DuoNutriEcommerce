using DuoNutri.Core;
using DuoNutri.Infra.Bling;
using DuoNutri.Infra.Data;
using DuoNutri.Infra.Services;
using DuoNutri.Infra.Sync;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

namespace DuoNutri.Infra.Tests;

public class MargemV2CoreTests
{
    [Fact]
    public void Frete_cobrado_do_cliente_entra_na_margem()
    {
        var sem = MargemCalculator.Calcular(new MargemEntrada(100m, 10m, 0, 0, 0, 0, 0, 0, 0, 40m, true, OrigemFinanceiro.Bling));
        var com = MargemCalculator.Calcular(new MargemEntrada(100m, 10m, 0, 0, 0, 0, 0, 0, 0, 40m, true, OrigemFinanceiro.Bling, FreteCobrado: 15m));
        sem.Margem.Should().Be(50m);
        com.Margem.Should().Be(65m);
        com.Receita.Should().Be(100m, "a receita de produtos nao muda; o frete e somado so na margem");
    }

    [Fact]
    public void Taxa_fixa_por_item_multiplica_pelas_unidades()
    {
        var porPedido = new CanalTaxas { ComissaoPct = 10, TaxaFixa = 6, TaxaFixaPorItem = false };
        var porItem = new CanalTaxas { ComissaoPct = 10, TaxaFixa = 6, TaxaFixaPorItem = true };
        MargemCalculator.Estimar(100m, porPedido, 3m).comissao.Should().Be(16m);
        MargemCalculator.Estimar(100m, porItem, 3m).comissao.Should().Be(28m);   // 10 + 6*3
        MargemCalculator.Estimar(100m, porItem, 0m).comissao.Should().Be(16m);   // nunca menos de 1 unidade
    }
}

public class FinanceiroV2Tests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 24, 15, 0, 0, TimeSpan.Zero);

    private static (AppDbContext db, FinanceiroService fin, DreService dre, MargemService margem) Criar()
    {
        var db = Infra.NovoDb();
        return (db, new FinanceiroService(db, new RelogioFixo(Agora)), new DreService(db), new MargemService(db));
    }

    [Fact]
    public async Task Custo_do_item_fica_congelado_quando_o_custo_do_produto_muda()
    {
        var db = Infra.NovoDb(); var bling = new ClienteBlingFake();
        var sync = new SyncService(db, bling, Options.Create(new BlingOptions { SituacaoCanceladaIds = [12] }), new RelogioFixo(Agora),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<SyncService>.Instance);
        bling.Produtos.Add(new BlingProduto { Id = 1, Codigo = "W", Nome = "Whey" });
        bling.Pedidos.Add(new BlingPedidoDetalhe { Id = 10, Numero = 1, Data = "2026-11-20", TotalProdutos = 100m, Total = 100m,
            Situacao = new BlingSituacao { Id = 9 }, Itens = [new BlingPedidoItem { Codigo = "W", Quantidade = 1, Valor = 100m, Produto = new BlingRef { Id = 1 } }] });
        await sync.SyncProdutosAsync();
        (await db.Produtos.SingleAsync()).PrecoCusto = 40m; await db.SaveChangesAsync();

        await sync.SyncPedidosAsync();
        (await db.PedidoItens.SingleAsync()).CustoUnitario.Should().Be(40m);

        (await db.Produtos.SingleAsync()).PrecoCusto = 90m; await db.SaveChangesAsync();   // custo sobe depois
        await sync.SyncPedidosAsync();                                                       // re-sync do mesmo pedido
        (await db.PedidoItens.SingleAsync()).CustoUnitario.Should().Be(40m, "o CMV historico nao muda ao reprocessar");

        var m = (await new MargemService(db).CalcularPedidosAsync(new Periodo(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)))).Single();
        m.Custo.Should().Be(40m);
    }

    [Fact]
    public async Task Recalcular_estimados_atualiza_so_os_estimados_e_respeita_taxa_por_item()
    {
        var (db, fin, _, _) = Criar();
        var canal = new Canal { Nome = "Mercado Livre", Tipo = "m", LojasBling = [new CanalLojaBling { BlingLojaId = 1 }] };
        db.Canais.Add(canal); await db.SaveChangesAsync();
        db.CanalTaxas.Add(new CanalTaxas { CanalId = canal.Id, ComissaoPct = 10, TaxaFixa = 6, TaxaFixaPorItem = false });
        Pedido P(long id, OrigemFinanceiro o, decimal com) => new()
        {
            BlingId = id, Origem = OrigemPedido.Bling, CanalId = canal.Id, Data = Agora, Situacao = "Atendido", TotalProdutos = 100m, Total = 100m,
            Itens = [new PedidoItem { Quantidade = 3, ValorUnitario = 33.33m }],
            Financeiro = new PedidoFinanceiro { Comissao = com, Origem = o },
        };
        db.Pedidos.AddRange(P(1, OrigemFinanceiro.Estimado, 16m), P(2, OrigemFinanceiro.Relatorio, 99m));
        await db.SaveChangesAsync();

        (await fin.RecalcularEstimadosAsync()).Should().Be(0, "nada mudou ainda");
        (await db.CanalTaxas.SingleAsync()).TaxaFixaPorItem = true; await db.SaveChangesAsync();
        (await fin.RecalcularEstimadosAsync()).Should().Be(1);

        var idEstimado = (await db.Pedidos.SingleAsync(p => p.BlingId == 1)).Id;
        var estimado = await db.PedidoFinanceiros.SingleAsync(f => f.PedidoId == idEstimado);
        estimado.Comissao.Should().Be(28m);
        (await db.PedidoFinanceiros.SingleAsync(f => f.Origem == OrigemFinanceiro.Relatorio)).Comissao.Should().Be(99m, "dado real nunca e recalculado");
    }

    [Fact]
    public async Task Lancamento_de_taxas_inclui_o_reembolso()
    {
        var (db, fin, _, _) = Criar();
        var canal = new Canal { Nome = "Amazon", Tipo = "m" };
        db.Canais.Add(canal);
        db.Pedidos.Add(new Pedido { BlingId = 1, Origem = OrigemPedido.Bling, Canal = canal, Data = Agora, Situacao = "Atendido", TotalProdutos = 100m, Total = 100m, Numero = "1",
            Financeiro = new PedidoFinanceiro { Comissao = 10m, Reembolso = 25m, Origem = OrigemFinanceiro.Relatorio } });
        await db.SaveChangesAsync();
        await fin.SincronizarLancamentosDePedidosAsync();
        (await db.Lancamentos.SingleAsync(l => l.Tipo == TipoLancamento.Saida)).Valor.Should().Be(35m);
    }

    [Fact]
    public async Task Dre_nao_duplica_cmv_com_compra_de_estoque_nem_taxas_automaticas()
    {
        var (db, fin, dre, _) = Criar();
        await fin.GarantirCategoriasAsync();
        var canal = new Canal { Nome = "Shopee", Tipo = "m" }; db.Canais.Add(canal);
        var prod = new Produto { Sku = "S", Nome = "n", PrecoCusto = 40m }; db.Produtos.Add(prod);
        await db.SaveChangesAsync();
        db.Pedidos.Add(new Pedido { BlingId = 1, Origem = OrigemPedido.Bling, Canal = canal, Data = Agora, Situacao = "Atendido", Numero = "1",
            TotalProdutos = 220m, TotalDesconto = 20m, TotalFrete = 10m, Total = 210m,
            Itens = [new PedidoItem { ProdutoId = prod.Id, Quantidade = 2, ValorUnitario = 110m, CustoUnitario = 40m }],
            Financeiro = new PedidoFinanceiro { Comissao = 20m, TarifaEnvio = 5m, Impostos = 8m, Reembolso = 0m, Origem = OrigemFinanceiro.Relatorio } });
        // Embalagem entra pelo USO, nao pela compra: 1 caixa de R$ 3 consumida no dia.
        var caixa = new EmbalagemItem { Nome = "Caixa G", Quantidade = 10, ValorUnitario = 3m };
        db.EmbalagemItens.Add(caixa);
        await db.SaveChangesAsync();
        db.EmbalagemUsos.Add(new EmbalagemUso
        {
            Data = new DateOnly(2026, 11, 24),
            Itens = [new EmbalagemUsoItem { ItemId = caixa.Id, Quantidade = 1, ValorUnitario = 3m }],
        });
        await db.SaveChangesAsync();
        await fin.SincronizarLancamentosDePedidosAsync();      // cria receita + "Taxas" automaticas (Origem=Pedido)
        var cats = await db.Categorias.ToListAsync();
        db.Lancamentos.AddRange(
            new Lancamento { Data = new DateOnly(2026, 11, 24), CategoriaId = cats.First(c => c.Nome == "Compra de Mercadorias / Estoque").Id, Tipo = TipoLancamento.Saida, Descricao = "compra", Valor = 500m, Status = StatusLancamento.Pago, Origem = OrigemLancamento.Manual },
            new Lancamento { Data = new DateOnly(2026, 11, 24), CategoriaId = cats.First(c => c.Nome == "Marketing e Tráfego").Id, Tipo = TipoLancamento.Saida, Descricao = "ads", Valor = 30m, Status = StatusLancamento.Pago, Origem = OrigemLancamento.Manual },
            new Lancamento { Data = new DateOnly(2026, 11, 24), CategoriaId = cats.First(c => c.Nome == "Marketing e Tráfego").Id, Tipo = TipoLancamento.Saida, Descricao = "pendente", Valor = 999m, Status = StatusLancamento.Pendente, Origem = OrigemLancamento.Manual },
            new Lancamento { Data = new DateOnly(2026, 11, 24), CategoriaId = cats.First(c => c.Nome == "Embalagens e Papelaria").Id, Tipo = TipoLancamento.Saida, Descricao = "compra de embalagem", Valor = 800m, Status = StatusLancamento.Pago, Origem = OrigemLancamento.Manual });
        await db.SaveChangesAsync();

        var r = await dre.GerarAsync(new Periodo(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)));
        r.ReceitaBruta.Should().Be(200m);          // 220 - 20 de desconto
        r.FreteCobrado.Should().Be(10m);
        r.ReceitaLiquida.Should().Be(210m);
        r.Cmv.Should().Be(80m);                    // 2 x 40, NAO 500 da compra de estoque
        r.LucroBruto.Should().Be(130m);
        r.TaxasEComissoes.Should().Be(20m); r.FreteLogistica.Should().Be(5m); r.Impostos.Should().Be(8m); r.Embalagem.Should().Be(3m);
        // So o "ads" pago. Fora: taxas automaticas, compra de mercadoria (vira CMV), pendente, e a compra de
        // embalagem de R$ 800 - esta ja aparece como consumo na linha Embalagem e contaria duas vezes aqui.
        r.DespesasOperacionais.Should().Be(30m);
        r.ResultadoOperacional.Should().Be(130m - 20m - 5m - 8m - 3m - 30m);
        r.CmvIncompleto.Should().BeFalse();
    }

    [Fact]
    public async Task Dre_sinaliza_cmv_incompleto_e_ignora_cancelados()
    {
        var (db, _, dre, _) = Criar();
        db.Pedidos.Add(new Pedido { BlingId = 1, Origem = OrigemPedido.Bling, Data = Agora, Situacao = "Atendido", TotalProdutos = 100m, Total = 100m,
            Itens = [new PedidoItem { Quantidade = 1, ValorUnitario = 100m }] });
        db.Pedidos.Add(new Pedido { BlingId = 2, Origem = OrigemPedido.Bling, Data = Agora, Situacao = "Cancelado", TotalProdutos = 999m, Total = 999m });
        await db.SaveChangesAsync();
        var r = await dre.GerarAsync(new Periodo(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)));
        r.ReceitaBruta.Should().Be(100m); r.Pedidos.Should().Be(1); r.CmvIncompleto.Should().BeTrue();
        r.Notas.Should().Contain(n => n.Contains("sem custo"));
    }
}
