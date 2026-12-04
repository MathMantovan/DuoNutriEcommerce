using System.Text;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using DuoNutri.Core;
using DuoNutri.Infra.Bling;
using DuoNutri.Infra.Data;
using DuoNutri.Infra.Importacoes;
using DuoNutri.Infra.Services;
using DuoNutri.Infra.Sync;

namespace DuoNutri.Infra.Tests;

public class ClienteBlingFake : IBlingClient
{
    public List<BlingCanal> Canais { get; } = new();
    public List<BlingProduto> Produtos { get; } = new();
    public List<BlingPedidoDetalhe> Pedidos { get; } = new();
    public List<BlingSaldo> Saldos { get; } = new();
    public List<(long produto, char op, decimal qtd)> Lancamentos { get; } = new();
    public bool FalharAoLancar { get; set; }
    public int DetalhesConsultados { get; private set; }

    private static async IAsyncEnumerable<T> De<T>(IEnumerable<T> l) { foreach (var i in l) { yield return i; await Task.Yield(); } }
    public IAsyncEnumerable<BlingPedidoResumo> ListarPedidosAsync(DateTime? a, DateTime? b, CancellationToken ct = default) => De<BlingPedidoResumo>(Pedidos);
    public Task<BlingPedidoDetalhe?> ObterPedidoAsync(long id, CancellationToken ct = default)
    { DetalhesConsultados++; return Task.FromResult(Pedidos.FirstOrDefault(p => p.Id == id)); }
    public IAsyncEnumerable<BlingProduto> ListarProdutosAsync(DateTime? a, CancellationToken ct = default) => De(Produtos);
    /// <summary>Separado de <see cref="Produtos"/> de proposito: no Bling real a listagem nao traz "precos".</summary>
    public List<BlingProduto> ProdutosDetalhe { get; } = new();
    public int ProdutosDetalheConsultados { get; private set; }
    public Task<BlingProduto?> ObterProdutoAsync(long id, CancellationToken ct = default)
    { ProdutosDetalheConsultados++; return Task.FromResult(ProdutosDetalhe.FirstOrDefault(p => p.Id == id)); }
    public IAsyncEnumerable<BlingSaldo> ListarSaldosAsync(IEnumerable<long> ids, CancellationToken ct = default) => De(Saldos.Where(s => ids.Contains(s.Produto!.Id!.Value)));
    public IAsyncEnumerable<BlingCanal> ListarCanaisAsync(CancellationToken ct = default) => De(Canais);
    public List<BlingProdutoNovo> ProdutosCriados { get; } = [];
    public List<BlingPedidoNovo> PedidosCriados { get; } = [];
    public bool FalharAoCriar { get; set; }
    public long ProximoId { get; set; } = 5000;
    public Task<long> CriarProdutoAsync(BlingProdutoNovo p, CancellationToken ct = default)
    {
        if (FalharAoCriar) throw new BlingException("Bling fora do ar", 500);
        ProdutosCriados.Add(p); return Task.FromResult(++ProximoId);
    }
    public Task<long> CriarPedidoVendaAsync(BlingPedidoNovo p, CancellationToken ct = default)
    {
        if (FalharAoCriar) throw new BlingException("Bling fora do ar", 500);
        PedidosCriados.Add(p); return Task.FromResult(++ProximoId);
    }
    public Task LancarEstoqueAsync(long p, char op, decimal q, decimal? c, string? o, CancellationToken ct = default)
    {
        if (FalharAoLancar) throw new BlingException("Bling fora do ar", 500);
        Lancamentos.Add((p, op, q)); return Task.CompletedTask;
    }
}

public class SyncServiceTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 24, 15, 0, 0, TimeSpan.Zero);

    private static (AppDbContext db, SyncService sync, ClienteBlingFake bling) Criar(string? situacoesCanceladas = null)
    {
        var db = Infra.NovoDb();
        var fake = new ClienteBlingFake();
        var opts = Microsoft.Extensions.Options.Options.Create(new BlingOptions { SituacaoCanceladaIds = [12] });
        var sync = new SyncService(db, fake, opts, new RelogioFixo(Agora),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<SyncService>.Instance);
        return (db, sync, fake);
    }

    /// <summary>
    /// Sem "precos" na resposta, o custo gravado fica como esta. Isso evita que uma listagem que nao traga
    /// precos zere o custo de todos os produtos de uma vez.
    /// </summary>
    [Fact]
    public async Task Sync_de_produtos_e_idempotente_e_nao_apaga_custo_quando_bling_nao_manda_precos()
    {
        var (db, sync, bling) = Criar();
        bling.Produtos.Add(new BlingProduto { Id = 1, Codigo = "WHEY", Nome = "Whey 900g" });
        var r1 = await sync.SyncProdutosAsync();
        r1.Inseridos.Should().Be(1);

        var p = await db.Produtos.SingleAsync();
        p.PrecoCusto = 55m; p.EstoqueMinimo = 7;
        await db.SaveChangesAsync();

        bling.Produtos[0].Nome = "Whey 900g Chocolate";
        var r2 = await sync.SyncProdutosAsync();

        r2.Inseridos.Should().Be(0);
        r2.Atualizados.Should().Be(1);
        (await db.Produtos.CountAsync()).Should().Be(1);
        var depois = await db.Produtos.SingleAsync();
        depois.Nome.Should().Be("Whey 900g Chocolate");
        depois.PrecoCusto.Should().Be(55m);
        depois.EstoqueMinimo.Should().Be(7);
    }

    [Fact]
    public async Task Sync_traz_o_custo_do_bling_preferindo_o_custo_medio()
    {
        var (db, sync, bling) = Criar();
        bling.Produtos.Add(new BlingProduto
        {
            Id = 1, Codigo = "WHEY", Nome = "Whey",
            Precos = new BlingPrecos { Preco = 149.90m, PrecoCusto = 80m, PrecoCustoMedio = 78.40m },
        });

        await sync.SyncProdutosAsync();

        (await db.Produtos.SingleAsync()).PrecoCusto.Should().Be(78.40m);
    }

    [Fact]
    public async Task Sync_cai_para_o_preco_de_custo_quando_nao_ha_custo_medio()
    {
        var (db, sync, bling) = Criar();
        bling.Produtos.Add(new BlingProduto
        {
            Id = 1, Codigo = "WHEY", Nome = "Whey",
            Precos = new BlingPrecos { PrecoCusto = 80m, PrecoCustoMedio = null },
        });

        await sync.SyncProdutosAsync();

        (await db.Produtos.SingleAsync()).PrecoCusto.Should().Be(80m);
    }

    /// <summary>Custo zero no Bling e "nao preenchido": gravar 0 faria a margem parecer 100%.</summary>
    [Fact]
    public async Task Sync_trata_custo_zero_como_sem_custo()
    {
        var (db, sync, bling) = Criar();
        bling.Produtos.Add(new BlingProduto
        {
            Id = 1, Codigo = "WHEY", Nome = "Whey",
            Precos = new BlingPrecos { PrecoCusto = 0m, PrecoCustoMedio = 0m },
        });

        await sync.SyncProdutosAsync();

        (await db.Produtos.SingleAsync()).PrecoCusto.Should().BeNull();
    }

    /// <summary>
    /// Caso real: GET /produtos nao devolve "precos". O custo entao vem de GET /produtos/{id}.
    /// </summary>
    [Fact]
    public async Task Sync_busca_o_custo_no_detalhe_quando_a_listagem_nao_traz_precos()
    {
        var (db, sync, bling) = Criar();
        bling.Produtos.Add(new BlingProduto { Id = 7, Codigo = "WHEY", Nome = "Whey" });
        bling.ProdutosDetalhe.Add(new BlingProduto
        {
            Id = 7, Codigo = "WHEY", Nome = "Whey",
            Precos = new BlingPrecos { PrecoCusto = 80m, PrecoCustoMedio = 78.40m },
        });

        await sync.SyncProdutosAsync();

        (await db.Produtos.SingleAsync()).PrecoCusto.Should().Be(78.40m);
        bling.ProdutosDetalheConsultados.Should().Be(1);
    }

    /// <summary>Se a listagem ja trouxe precos, nao se gasta uma requisicao por produto.</summary>
    [Fact]
    public async Task Sync_nao_consulta_o_detalhe_quando_a_listagem_traz_precos()
    {
        var (_, sync, bling) = Criar();
        bling.Produtos.Add(new BlingProduto
        {
            Id = 7, Codigo = "WHEY", Nome = "Whey",
            Precos = new BlingPrecos { PrecoCustoMedio = 78.40m },
        });

        await sync.SyncProdutosAsync();

        bling.ProdutosDetalheConsultados.Should().Be(0);
    }

    /// <summary>Falha ao ler o custo de um produto nao pode derrubar o sync dos outros.</summary>
    [Fact]
    public async Task Detalhe_sem_resposta_nao_quebra_o_sync()
    {
        var (db, sync, bling) = Criar();
        bling.Produtos.Add(new BlingProduto { Id = 7, Codigo = "WHEY", Nome = "Whey" });
        bling.Produtos.Add(new BlingProduto { Id = 8, Codigo = "CREA", Nome = "Creatina" });
        bling.ProdutosDetalhe.Add(new BlingProduto { Id = 8, Precos = new BlingPrecos { PrecoCusto = 61.90m } });

        var r = await sync.SyncProdutosAsync();

        r.Inseridos.Should().Be(2);
        (await db.Produtos.SingleAsync(p => p.Sku == "WHEY")).PrecoCusto.Should().BeNull();
        (await db.Produtos.SingleAsync(p => p.Sku == "CREA")).PrecoCusto.Should().Be(61.90m);
    }

    /// <summary>O Bling e dono do custo: quando ele manda precos, o valor que estava aqui da lugar.</summary>
    [Fact]
    public async Task Sync_sobrescreve_o_custo_local_quando_o_bling_manda_precos()
    {
        var (db, sync, bling) = Criar();
        bling.Produtos.Add(new BlingProduto { Id = 1, Codigo = "WHEY", Nome = "Whey" });
        await sync.SyncProdutosAsync();
        var p = await db.Produtos.SingleAsync();
        p.PrecoCusto = 55m;
        await db.SaveChangesAsync();

        bling.Produtos[0].Precos = new BlingPrecos { PrecoCustoMedio = 78.40m };
        await sync.SyncProdutosAsync();

        (await db.Produtos.SingleAsync()).PrecoCusto.Should().Be(78.40m);
    }

    [Fact]
    public async Task Sync_de_pedidos_e_idempotente_mapeia_canal_itens_e_cancelamento()
    {
        var (db, sync, bling) = Criar();
        bling.Canais.Add(new BlingCanal { Id = 700, Descricao = "Mercado Livre - Loja", Tipo = "MercadoLivre" });
        bling.Produtos.Add(new BlingProduto { Id = 1, Codigo = "WHEY", Nome = "Whey" });
        bling.Pedidos.Add(new BlingPedidoDetalhe
        {
            Id = 10, Numero = 1001, NumeroLoja = "ML-1", Data = "2026-11-20", TotalProdutos = 200m, Total = 215m,
            Situacao = new BlingSituacao { Id = 9 }, Loja = new BlingRef { Id = 700 },
            Transporte = new BlingTransporte { Frete = 15m }, Desconto = new BlingDesconto { Valor = 10m, Unidade = "PERCENTUAL" },
            Itens = [new BlingPedidoItem { Codigo = "WHEY", Descricao = "Whey", Quantidade = 2, Valor = 100m, Produto = new BlingRef { Id = 1 } }],
        });
        bling.Pedidos.Add(new BlingPedidoDetalhe
        {
            Id = 11, Numero = 1002, Data = "2026-11-21", TotalProdutos = 50m, Total = 50m,
            Situacao = new BlingSituacao { Id = 12 }, Loja = new BlingRef { Id = 700 },
            Itens = [new BlingPedidoItem { Codigo = "WHEY", Quantidade = 1, Valor = 50m }],
        });

        await sync.SyncCanaisAsync();
        await sync.SyncProdutosAsync();
        var r1 = await sync.SyncPedidosAsync();
        r1.Inseridos.Should().Be(2);
        var r2 = await sync.SyncPedidosAsync();
        r2.Inseridos.Should().Be(0);
        bling.DetalhesConsultados.Should().Be(4, "todo pedido listado como alterado tem o detalhe rebuscado (itens/frete podem mudar sem mudar total)");

        (await db.Pedidos.CountAsync()).Should().Be(2);
        var p = await db.Pedidos.Include(x => x.Itens).Include(x => x.Canal).SingleAsync(x => x.BlingId == 10);
        p.Canal!.Nome.Should().Be("Mercado Livre");
        p.TotalDesconto.Should().Be(20m);           // 10% de 200
        p.TotalFrete.Should().Be(15m);
        p.Itens.Should().ContainSingle().Which.ProdutoId.Should().NotBeNull();
        p.Data.Should().Be(new DateTimeOffset(2026, 11, 20, 3, 0, 0, TimeSpan.Zero));  // meia-noite em Sao Paulo
        (await db.Pedidos.SingleAsync(x => x.BlingId == 11)).Situacao.Should().Be("Cancelado");
        (await db.SyncEstados.SingleAsync(s => s.Recurso == "pedidos")).CursorData.Should().Be(Agora);
    }

    [Fact]
    public async Task Varios_canais_do_Bling_com_o_mesmo_nome_caem_no_mesmo_canal()
    {
        // Os canais de venda reais da conta: "TikTok" (inativo) e "TikTok Shop" normalizam para TikTok.
        var (db, sync, bling) = Criar();
        await new DbSeeder(db, new FinanceiroService(db, new RelogioFixo(Agora)), new RelogioFixo(Agora)).GarantirBaseAsync();
        bling.Canais.AddRange([
            new BlingCanal { Id = 206259968, Descricao = "Mercado Livre", Tipo = "MercadoLivre", Situacao = 1 },
            new BlingCanal { Id = 206297147, Descricao = "Shopee", Tipo = "Shopee", Situacao = 1 },
            new BlingCanal { Id = 206335997, Descricao = "Amazon", Tipo = "Amazon", Situacao = 1 },
            new BlingCanal { Id = 206336061, Descricao = "TikTok", Tipo = "TikTok", Situacao = 2 },
            new BlingCanal { Id = 206344602, Descricao = "TikTok Shop", Tipo = "TikTok", Situacao = 1 },
        ]);
        BlingPedidoDetalhe Ped(long id, long loja) => new()
        {
            Id = id, Numero = id, Data = "2026-11-20", TotalProdutos = 10m, Total = 10m, Situacao = new BlingSituacao { Id = 9 },
            Loja = new BlingRef { Id = loja }, Itens = [new BlingPedidoItem { Codigo = "X", Quantidade = 1, Valor = 10m }],
        };
        bling.Pedidos.AddRange([Ped(1, 206336061), Ped(2, 206344602)]);   // um pedido antigo do TikTok inativo, um do TikTok Shop

        var r1 = await sync.SyncCanaisAsync();
        var r2 = await sync.SyncCanaisAsync();   // idempotente
        await sync.SyncPedidosAsync();

        r1.Inseridos.Should().Be(5);
        r2.Inseridos.Should().Be(0); r2.Atualizados.Should().Be(5);
        (await db.Canais.CountAsync(c => c.Nome == "TikTok")).Should().Be(1);
        var tiktok = await db.Canais.Include(c => c.LojasBling).SingleAsync(c => c.Nome == "TikTok");
        tiktok.LojasBling.Select(l => (l.BlingLojaId, l.Ativa)).Should().BeEquivalentTo([(206336061L, false), (206344602L, true)]);
        (await db.Pedidos.Where(p => p.CanalId == tiktok.Id).CountAsync()).Should().Be(2);
    }

    [Fact]
    public async Task Situacao_do_pedido_vem_so_com_id_e_recebe_o_nome_padrao_do_Bling()
    {
        // A API de pedidos devolve {"id": 9, "valor": 1}, sem nome.
        var (db, sync, bling) = Criar();
        BlingPedidoDetalhe Ped(long id, long situacao) => new()
        {
            Id = id, Numero = id, Data = "2026-11-20", TotalProdutos = 10m, Total = 10m, Situacao = new BlingSituacao { Id = situacao, Valor = 1 },
            Itens = [new BlingPedidoItem { Codigo = "X", Quantidade = 1, Valor = 10m }],
        };
        bling.Pedidos.AddRange([Ped(1, 9), Ped(2, 15), Ped(3, 12), Ped(4, 777)]);

        await sync.SyncPedidosAsync();

        var porId = await db.Pedidos.ToDictionaryAsync(p => p.BlingId!.Value, p => p.Situacao);
        porId.Should().BeEquivalentTo(new Dictionary<long, string>
        {
            [1] = "Atendido", [2] = "Em andamento", [3] = "Cancelado", [4] = "Situacao 777",
        });
    }

    [Fact]
    public void Situacoes_personalizadas_da_conta_somam_aos_nomes_padrao()
    {
        using var sp = Infra.Container(cfg: new() { ["Bling:Situacoes:777"] = "Separação" });
        var s = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<BlingOptions>>().Value.Situacoes;

        s[777].Should().Be("Separação");
        s[9].Should().Be("Atendido");
    }

    [Fact]
    public async Task Sync_de_pedidos_numa_instalacao_nova_vincula_os_canais_antes()
    {
        var (db, sync, bling) = Criar();
        bling.Canais.Add(new BlingCanal { Id = 1, Descricao = "Shopee", Situacao = 1 });
        bling.Pedidos.Add(new BlingPedidoDetalhe
        {
            Id = 5, Numero = 5, Data = "2026-11-20", TotalProdutos = 10m, Total = 10m, Situacao = new BlingSituacao { Id = 6 },
            Loja = new BlingRef { Id = 1 }, Itens = [new BlingPedidoItem { Codigo = "X", Quantidade = 1, Valor = 10m }],
        });

        await sync.SyncPedidosAsync();   // sem ter rodado o sync de canais

        (await db.Pedidos.Include(p => p.Canal).SingleAsync()).Canal!.Nome.Should().Be("Shopee");
    }

    [Fact]
    public async Task Loja_do_Bling_muda_de_canal_quando_vira_a_loja_propria()
    {
        var db = Infra.NovoDb();
        var bling = new ClienteBlingFake();
        bling.Canais.Add(new BlingCanal { Id = 50, Descricao = "Site", Situacao = 1 });
        SyncService Sync(long? lojaPropria) => new(db, bling, Microsoft.Extensions.Options.Options.Create(new BlingOptions { LojaProprioId = lojaPropria }),
            new RelogioFixo(Agora), Microsoft.Extensions.Logging.Abstractions.NullLogger<SyncService>.Instance);

        await Sync(null).SyncCanaisAsync();
        await Sync(50).SyncCanaisAsync();      // BLING_LOJA_PROPRIO_ID configurado depois

        var loja = await db.CanaisLojasBling.SingleAsync();
        (await db.Canais.SingleAsync(c => c.Id == loja.CanalId)).Nome.Should().Be(Canais.Loja);
    }

    [Fact]
    public async Task Pedido_que_muda_de_situacao_e_atualizado_sem_duplicar()
    {
        var (db, sync, bling) = Criar();
        bling.Canais.Add(new BlingCanal { Id = 1, Descricao = "Shopee" });
        var ped = new BlingPedidoDetalhe
        {
            Id = 5, Numero = 5, Data = "2026-11-20", TotalProdutos = 10m, Total = 10m, Situacao = new BlingSituacao { Id = 6 },
            Loja = new BlingRef { Id = 1 }, Itens = [new BlingPedidoItem { Codigo = "X", Quantidade = 1, Valor = 10m }],
        };
        bling.Pedidos.Add(ped);
        await sync.SyncCanaisAsync(); await sync.SyncPedidosAsync();
        ped.Situacao = new BlingSituacao { Id = 12 };
        var r = await sync.SyncPedidosAsync();

        r.Atualizados.Should().Be(1);
        (await db.Pedidos.CountAsync()).Should().Be(1);
        (await db.Pedidos.SingleAsync()).Situacao.Should().Be("Cancelado");
        (await db.PedidoItens.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task Sync_de_estoque_grava_saldo_fisico()
    {
        var (db, sync, bling) = Criar();
        bling.Produtos.Add(new BlingProduto { Id = 1, Codigo = "A", Nome = "A" });
        bling.Saldos.Add(new BlingSaldo { Produto = new BlingRef { Id = 1 }, SaldoFisicoTotal = 42m });
        await sync.SyncProdutosAsync();
        await sync.SyncEstoqueAsync();
        (await db.EstoqueSaldos.SingleAsync()).Saldo.Should().Be(42m);
    }
}

public class MovimentacaoServiceTests
{
    private static (AppDbContext db, MovimentacaoService svc, ClienteBlingFake bling, Produto p) Criar(bool readOnly)
    {
        var db = Infra.NovoDb();
        var bling = new ClienteBlingFake();
        var opts = Microsoft.Extensions.Options.Options.Create(new BlingOptions { ReadOnly = readOnly });
        var clock = new RelogioFixo(new DateTimeOffset(2026, 11, 24, 15, 0, 0, TimeSpan.Zero));
        var log = Microsoft.Extensions.Logging.Abstractions.NullLogger<SyncService>.Instance;
        var sync = new SyncService(db, bling, opts, clock, log);
        var svc = new MovimentacaoService(db, bling, sync, opts, clock,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<MovimentacaoService>.Instance);
        var p = new Produto { BlingId = 77, Sku = "S", Nome = "Prod" };
        db.Produtos.Add(p); db.SaveChanges();
        return (db, svc, bling, p);
    }

    [Fact]
    public async Task Somente_leitura_salva_mas_nao_envia_ao_bling()
    {
        var (db, svc, bling, p) = Criar(readOnly: true);
        var m = await svc.CriarAsync(new NovaMovimentacao(p.Id, TipoMovimentacao.Entrada, 10, 5m, "x"), "admin");
        await svc.EnviarAoBlingAsync(m.Id);

        bling.Lancamentos.Should().BeEmpty();
        (await db.Movimentacoes.SingleAsync()).BlingSyncStatus.Should().Be(SyncStatus.Pendente);
    }

    [Fact]
    public async Task Envio_com_sucesso_marca_ok_e_resincroniza_o_saldo()
    {
        var (db, svc, bling, p) = Criar(readOnly: false);
        bling.Saldos.Add(new BlingSaldo { Produto = new BlingRef { Id = 77 }, SaldoFisicoTotal = 10m });
        var m = await svc.CriarAsync(new NovaMovimentacao(p.Id, TipoMovimentacao.Entrada, 10, null, null), "admin");
        await svc.EnviarAoBlingAsync(m.Id);

        bling.Lancamentos.Should().ContainSingle().Which.Should().Be((77L, 'E', 10m));
        (await db.Movimentacoes.SingleAsync()).BlingSyncStatus.Should().Be(SyncStatus.Ok);
        (await db.EstoqueSaldos.SingleAsync()).Saldo.Should().Be(10m);
    }

    [Fact]
    public async Task Falha_no_envio_marca_erro_guarda_mensagem_e_propaga_para_o_retry()
    {
        var (db, svc, bling, p) = Criar(readOnly: false);
        bling.FalharAoLancar = true;
        var m = await svc.CriarAsync(new NovaMovimentacao(p.Id, TipoMovimentacao.Saida, 3, null, null), "admin");

        var act = () => svc.EnviarAoBlingAsync(m.Id);
        await act.Should().ThrowAsync<BlingException>();

        var salvo = await db.Movimentacoes.SingleAsync();
        salvo.BlingSyncStatus.Should().Be(SyncStatus.Erro);
        salvo.BlingErro.Should().Contain("fora do ar");

        bling.FalharAoLancar = false;                    // retry
        await svc.EnviarAoBlingAsync(m.Id);
        (await db.Movimentacoes.SingleAsync()).BlingSyncStatus.Should().Be(SyncStatus.Ok);
    }

    [Fact]
    public async Task Entrada_com_custo_gera_saida_no_caixa_sem_mexer_no_custo_do_produto()
    {
        var (db, svc, _, p) = Criar(readOnly: true);
        var custoAntes = (await db.Produtos.SingleAsync()).PrecoCusto;
        await svc.CriarAsync(new NovaMovimentacao(p.Id, TipoMovimentacao.Entrada, 20, 12.5m, "NF 1"), "admin");

        // O custo do cadastro e espelho do Bling: movimentacao nao escreve nele.
        (await db.Produtos.SingleAsync()).PrecoCusto.Should().Be(custoAntes);
        var l = await db.Lancamentos.Include(x => x.Categoria).SingleAsync();
        l.Tipo.Should().Be(TipoLancamento.Saida);
        l.Valor.Should().Be(250m);
        l.Categoria!.Nome.Should().Be("Compra de Mercadorias / Estoque");
    }

    [Fact]
    public async Task Valida_quantidade_e_produto()
    {
        var (_, svc, _, p) = Criar(readOnly: true);
        await ((Func<Task>)(() => svc.CriarAsync(new NovaMovimentacao(p.Id, TipoMovimentacao.Entrada, 0, null, null), "a")))
            .Should().ThrowAsync<ArgumentException>();
        await ((Func<Task>)(() => svc.CriarAsync(new NovaMovimentacao(999, TipoMovimentacao.Entrada, 1, null, null), "a")))
            .Should().ThrowAsync<ArgumentException>();
    }
}

public class ParsersTests
{
    private const string CsvML =
        "Vendas BR;;;;;;\n" +
        "N.º de venda;Data de venda;Título do anúncio;UNID.;Receita por produtos (BRL);Tarifa de venda e impostos (BRL);Tarifas de envio (BRL);Cancelamentos e reembolsos (BRL);Total creditado em conta\n" +
        "2000001;10/11/2026;Whey;1;\"129,90\";\"-20,78\";\"-12,00\";0;\"97,12\"\n" +
        "2000002;11/11/2026;Creatina;2;\"179,80\";\"-28,77\";\"-15,50\";\"-179,80\";\"0\"\n";

    [Fact]
    public void Le_csv_do_mercado_livre_com_titulo_antes_do_cabecalho()
    {
        var linhas = Parsers.MercadoLivre.Ler(Tabela.Ler(Encoding.UTF8.GetBytes(CsvML), "vendas.csv"));
        linhas.Should().HaveCount(2);
        linhas[0].IdPedido.Should().Be("2000001");
        linhas[0].Comissao.Should().Be(20.78m);       // custo sempre positivo
        linhas[0].TarifaEnvio.Should().Be(12m);
        linhas[0].ValorLiquido.Should().Be(97.12m);
        linhas[0].Data.Should().Be(new DateOnly(2026, 11, 10));
        linhas[1].Reembolso.Should().Be(179.80m);
    }

    [Fact]
    public void Tiktok_soma_colunas_de_comissao_e_impostos()
    {
        var csv = "ID do pedido,Data de criação do pedido,Tarifa de comissão da plataforma,Taxas de serviço,Impostos,ICMS DIFAL,Custo líquido de frete,Valor estimado a ser liquidado\n" +
                  "5781234567890,2026-11-12 10:00:00,\"-8,00\",\"-2,00\",\"-3,00\",\"-1,50\",\"-6,00\",\"79,50\"\n";
        var l = Parsers.TikTok.Ler(Tabela.Ler(Encoding.UTF8.GetBytes(csv), "tt.csv")).Single();
        l.Comissao.Should().Be(10m);
        l.Impostos.Should().Be(4.5m);
        l.CustoEnvio.Should().Be(6m);
        l.ValorLiquido.Should().Be(79.5m);
    }

    [Fact]
    public void Layout_inesperado_gera_erro_claro_e_canais_sem_parser_sao_recusados()
    {
        var csv = "Coluna A;Coluna B\n1;2\n";
        var act = () => Parsers.MercadoLivre.Ler(Tabela.Ler(Encoding.UTF8.GetBytes(csv), "x.csv"));
        act.Should().Throw<RelatorioInvalidoException>().WithMessage("*Layout*Mercado Livre*");
        ((Action)(() => Parsers.Obter("Amazon"))).Should().Throw<RelatorioInvalidoException>().WithMessage("*Amazon*relatorio de exemplo*");
        Parsers.Suportado("Shopee").Should().BeFalse();
    }

    [Theory]
    [InlineData("1.234,56", 1234.56)]
    [InlineData("-12,30", -12.30)]
    [InlineData("12.5", 12.5)]
    [InlineData("R$ 10,00", 10)]
    [InlineData("(5,00)", -5)]
    [InlineData("", 0)]
    public void Numeros_em_formato_brasileiro_e_internacional(string s, double esperado) =>
        Tabela.Numero(s).Should().Be((decimal)esperado);
}

public class ImportacaoServiceTests
{
    private static (AppDbContext db, ImportacaoService svc, Canal ml) Criar()
    {
        var db = Infra.NovoDb();
        var clock = new RelogioFixo(new DateTimeOffset(2026, 11, 24, 15, 0, 0, TimeSpan.Zero));
        var ml = new Canal { Nome = "Mercado Livre" };
        db.Canais.Add(ml);
        db.Pedidos.Add(new Pedido { BlingId = 1, Numero = "1", NumeroLoja = "2000001", Canal = ml, Data = clock.Agora, Situacao = "Atendido", TotalProdutos = 129.90m, Total = 129.90m });
        db.SaveChanges();
        var fin = new FinanceiroService(db, clock);
        return (db, new ImportacaoService(db, fin, clock), ml);
    }

    private static readonly byte[] Arquivo = Encoding.UTF8.GetBytes(
        "N.º de venda;Data de venda;Tarifa de venda e impostos (BRL);Tarifas de envio (BRL);Total creditado em conta\n" +
        "2000001;10/11/2026;\"-20,78\";\"-12,00\";\"97,12\"\n" +
        "9999999;10/11/2026;\"-1,00\";0;\"1,00\"\n");

    [Fact]
    public async Task Previa_nao_grava_e_lista_linhas_sem_pedido()
    {
        var (db, svc, ml) = Criar();
        var p = await svc.PreviaAsync(ml.Id, Arquivo, "ml.csv");

        p.LinhasLidas.Should().Be(2);
        p.Casadas.Should().Be(1);
        p.SemCorrespondencia.Should().Be(1);
        p.NaoCasadas.Single().IdPedido.Should().Be("9999999");
        p.TotalTaxas.Should().Be(32.78m);
        (await db.Importacoes.CountAsync()).Should().Be(0);
        (await db.PedidoFinanceiros.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Confirmar_grava_taxas_reais_e_nao_permite_reimportar_o_mesmo_arquivo()
    {
        var (db, svc, ml) = Criar();
        await svc.ConfirmarAsync(ml.Id, Arquivo, "ml.csv", "admin");

        var f = await db.PedidoFinanceiros.SingleAsync();
        f.Comissao.Should().Be(20.78m);
        f.TarifaEnvio.Should().Be(12m);
        f.ValorLiquidoRecebido.Should().Be(97.12m);
        f.Origem.Should().Be(OrigemFinanceiro.Relatorio);
        (await db.Importacoes.SingleAsync()).LinhasErro.Should().Be(1);

        var act = () => svc.ConfirmarAsync(ml.Id, Arquivo, "ml.csv", "admin");
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*ja foi importado*");
        (await db.PedidoFinanceiros.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task Outro_arquivo_com_o_mesmo_pedido_sobrescreve_sem_duplicar()
    {
        var (db, svc, ml) = Criar();
        await svc.ConfirmarAsync(ml.Id, Arquivo, "ml.csv", "admin");
        var corrigido = Encoding.UTF8.GetBytes(
            "N.º de venda;Data de venda;Tarifa de venda e impostos (BRL);Tarifas de envio (BRL);Total creditado em conta\n2000001;10/11/2026;\"-25,00\";0;\"100,00\"\n");
        await svc.ConfirmarAsync(ml.Id, corrigido, "ml2.csv", "admin");

        (await db.PedidoFinanceiros.CountAsync()).Should().Be(1);
        (await db.PedidoFinanceiros.SingleAsync()).Comissao.Should().Be(25m);
    }

    [Fact]
    public async Task Amazon_e_recusada_ate_existir_relatorio_de_exemplo()
    {
        var (db, svc, _) = Criar();
        var amz = new Canal { Nome = "Amazon" }; db.Canais.Add(amz); await db.SaveChangesAsync();
        var act = () => svc.PreviaAsync(amz.Id, Arquivo, "a.csv");
        await act.Should().ThrowAsync<RelatorioInvalidoException>();
    }
}

public class FinanceiroEVendaDiretaTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 24, 15, 0, 0, TimeSpan.Zero);

    private static async Task<(AppDbContext db, FinanceiroService fin, VendaDiretaService vd, Produto p)> Criar()
    {
        var db = Infra.NovoDb();
        var clock = new RelogioFixo(Agora);
        var fin = new FinanceiroService(db, clock);
        await new DbSeeder(db, fin, clock).GarantirBaseAsync();
        var opts = Microsoft.Extensions.Options.Options.Create(new BlingOptions { ReadOnly = true });
        var bling = new ClienteBlingFake();
        var sync = new SyncService(db, bling, opts, clock, Microsoft.Extensions.Logging.Abstractions.NullLogger<SyncService>.Instance);
        var mov = new MovimentacaoService(db, bling, sync, opts, clock, Microsoft.Extensions.Logging.Abstractions.NullLogger<MovimentacaoService>.Instance);
        var p = new Produto { BlingId = 1, Sku = "W", Nome = "Whey", PrecoCusto = 40m };
        db.Produtos.Add(p); await db.SaveChangesAsync();
        return (db, fin, new VendaDiretaService(db, mov, clock), p);
    }

    [Fact]
    public async Task Base_traz_as_categorias_da_planilha_e_os_6_canais()
    {
        var (db, _, _, _) = await Criar();
        (await db.Categorias.CountAsync()).Should().Be(FinanceiroService.CategoriasPadrao.Length);
        (await db.Canais.Select(c => c.Nome).ToListAsync()).Should()
            .BeEquivalentTo("Amazon", "Mercado Livre", "TikTok", "Shopee", Canais.VendaDireta, Canais.Loja);
    }

    [Fact]
    public async Task Resumo_soma_apenas_pagos_e_calcula_percentuais_por_categoria()
    {
        var (db, fin, _, _) = await Criar();
        var venda = await db.Categorias.FirstAsync(c => c.Nome == "Mercado Livre");
        var mkt = await db.Categorias.FirstAsync(c => c.Nome == "Marketing e Tráfego");
        var hoje = new DateOnly(2026, 11, 10);
        await fin.CriarAsync(new NovoLancamento(hoje, venda.Id, "Venda", null, 1000m, StatusLancamento.Pago, null));
        await fin.CriarAsync(new NovoLancamento(hoje, venda.Id, "A receber", null, 500m, StatusLancamento.Pendente, null));
        await fin.CriarAsync(new NovoLancamento(hoje, mkt.Id, "Ads", null, 250m, StatusLancamento.Pago, null));

        var r = await fin.ResumoAsync(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30));
        r.Receitas.Should().Be(1000m);
        r.Despesas.Should().Be(250m);
        r.Saldo.Should().Be(750m);
        r.MargemPct.Should().Be(0.75m);
        r.PendenteReceber.Should().Be(500m);
        r.Categorias.Single(c => c.Categoria == "Marketing e Tráfego").PctDoTotal.Should().Be(1m);

        var fluxo = await fin.FluxoMensalAsync(2026);
        fluxo.Single(m => m.Mes == 11).Resultado.Should().Be(750m);
        fluxo.Single(m => m.Mes == 12).Entradas.Should().Be(0m);
    }

    [Fact]
    public async Task Lancamentos_validam_valor_e_automaticos_nao_sao_editaveis()
    {
        var (db, fin, _, _) = await Criar();
        var cat = await db.Categorias.FirstAsync();
        await ((Func<Task>)(() => fin.CriarAsync(new NovoLancamento(new DateOnly(2026, 11, 1), cat.Id, "x", null, 0m, StatusLancamento.Pago, null))))
            .Should().ThrowAsync<ArgumentException>();
        db.Lancamentos.Add(new Lancamento { CategoriaId = cat.Id, Tipo = cat.Tipo, Descricao = "auto", Valor = 1, Origem = OrigemLancamento.Pedido });
        await db.SaveChangesAsync();
        var id = (await db.Lancamentos.SingleAsync()).Id;
        await ((Func<Task>)(() => fin.ExcluirAsync(id))).Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task Lancamentos_de_pedidos_sao_idempotentes_acompanham_taxas_e_cancelamento()
    {
        var (db, fin, _, _) = await Criar();
        var ml = await db.Canais.FirstAsync(c => c.Nome == "Mercado Livre");
        var ped = new Pedido
        {
            BlingId = 1, Numero = "1", CanalId = ml.Id, Data = Agora, Situacao = "Atendido", TotalProdutos = 200m, TotalDesconto = 20m, Total = 180m,
            Financeiro = new PedidoFinanceiro { Comissao = 30m, TarifaEnvio = 10m, Origem = OrigemFinanceiro.Relatorio },
        };
        db.Pedidos.Add(ped); await db.SaveChangesAsync();

        (await fin.SincronizarLancamentosDePedidosAsync()).Should().Be(2);
        (await fin.SincronizarLancamentosDePedidosAsync()).Should().Be(0);

        var ls = await db.Lancamentos.Include(l => l.Categoria).ToListAsync();
        ls.Single(l => l.Tipo == TipoLancamento.Entrada).Valor.Should().Be(180m);
        ls.Single(l => l.Tipo == TipoLancamento.Entrada).Categoria!.Nome.Should().Be("Mercado Livre");
        ls.Single(l => l.Tipo == TipoLancamento.Saida).Valor.Should().Be(40m);

        ped.Situacao = "Cancelado"; await db.SaveChangesAsync();
        await fin.SincronizarLancamentosDePedidosAsync();
        (await db.Lancamentos.ToListAsync()).Should().OnlyContain(l => l.Status == StatusLancamento.Cancelado);
        var r = await fin.ResumoAsync(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30));
        r.Receitas.Should().Be(0m);
    }

    [Fact]
    public async Task Venda_direta_cria_pedido_local_entrada_no_caixa_e_baixa_de_estoque()
    {
        var (db, _, vd, p) = await Criar();
        var r = await vd.CriarAsync(new NovaVendaDireta(new DateOnly(2026, 11, 20), "Maria", "Pix", true, 10m, 0m, null,
            [new ItemVendaDireta(p.Id, 2, 100m)]), "admin");

        var ped = await db.Pedidos.Include(x => x.Itens).Include(x => x.Canal).SingleAsync();
        ped.Origem.Should().Be(OrigemPedido.Local);
        ped.BlingId.Should().BeNull();
        ped.Canal!.Nome.Should().Be(Canais.VendaDireta);
        ped.TotalProdutos.Should().Be(200m);
        (await db.Lancamentos.SingleAsync()).Valor.Should().Be(190m);
        var mov = await db.Movimentacoes.SingleAsync();
        mov.Tipo.Should().Be(TipoMovimentacao.Saida);
        mov.Quantidade.Should().Be(2m);
        r.MovimentacaoIds.Should().ContainSingle();

        var estornos = await vd.CancelarAsync(ped.Id, "admin");
        estornos.Should().ContainSingle();
        (await db.Pedidos.SingleAsync()).Situacao.Should().Be("Cancelado");
        (await db.Lancamentos.SingleAsync()).Status.Should().Be(StatusLancamento.Cancelado);
        (await db.Movimentacoes.CountAsync(m => m.Tipo == TipoMovimentacao.Entrada)).Should().Be(1);
    }

    [Fact]
    public async Task Venda_direta_valida_itens_e_desconto()
    {
        var (_, _, vd, p) = await Criar();
        await ((Func<Task>)(() => vd.CriarAsync(new NovaVendaDireta(null, null, null, true, 0, 0, null, []), "a")))
            .Should().ThrowAsync<ArgumentException>();
        await ((Func<Task>)(() => vd.CriarAsync(new NovaVendaDireta(null, null, null, true, 999m, 0, null, [new ItemVendaDireta(p.Id, 1, 10m)]), "a")))
            .Should().ThrowAsync<ArgumentException>();
    }
}
