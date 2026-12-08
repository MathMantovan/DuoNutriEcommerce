using Microsoft.EntityFrameworkCore;
using DuoNutri.Core;
using DuoNutri.Infra.Data;
using DuoNutri.Infra.Services;
using FluentAssertions;
using Xunit;

namespace DuoNutri.Infra.Tests;

/// <summary>
/// Embalagem como estoque: a compra entra pelo caixa e vira saldo; so o uso do dia vira custo do pedido.
/// </summary>
public class EmbalagemTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 24, 12, 0, 0, TimeSpan.FromHours(-3));
    private static readonly DateOnly Hoje = new(2026, 11, 24);

    private static (AppDbContext db, EmbalagemService s, FinanceiroService fin) Criar()
    {
        var db = Infra.NovoDb();
        var relogio = new RelogioFixo(Agora);
        return (db, new EmbalagemService(db, relogio), new FinanceiroService(db, relogio));
    }

    /// <summary>Saida ja lancada no caixa, na categoria que o servico exige.</summary>
    private static async Task<Lancamento> CompraNoCaixa(AppDbContext db, FinanceiroService fin, decimal valor = 800m,
        string categoria = EmbalagemService.CategoriaCompra)
    {
        await fin.GarantirCategoriasAsync();
        var cat = await db.Categorias.FirstAsync(c => c.Nome == categoria && c.Tipo == TipoLancamento.Saida);
        var l = new Lancamento
        {
            Data = Hoje, CategoriaId = cat.Id, Tipo = TipoLancamento.Saida, Descricao = "Compra de embalagens",
            Valor = valor, Status = StatusLancamento.Pago, Origem = OrigemLancamento.Manual,
        };
        db.Lancamentos.Add(l);
        await db.SaveChangesAsync();
        return l;
    }

    private static NovaCompra Repartido(int lancamentoId) => new(lancamentoId,
    [
        new NovaCompraItem("Caixa G", 10, 40m),
        new NovaCompraItem("Sacola PP", 10, 20m),
        new NovaCompraItem("Caixa M", 10, 20m),
    ]);

    // ---------------- Compra ----------------

    [Fact]
    public async Task Compra_reparte_o_lancamento_em_itens_de_estoque()
    {
        var (db, s, fin) = Criar();
        var l = await CompraNoCaixa(db, fin);

        await s.RegistrarCompraAsync(Repartido(l.Id), "admin");

        var estoque = await s.EstoqueAsync();
        estoque.Itens.Should().HaveCount(3);
        estoque.ValorTotal.Should().Be(800m);
        var caixaG = estoque.Itens.Single(i => i.Nome == "Caixa G");
        caixaG.Quantidade.Should().Be(10);
        caixaG.ValorUnitario.Should().Be(40m);
        caixaG.ValorTotal.Should().Be(400m);
    }

    [Fact]
    public async Task Segunda_compra_do_mesmo_tipo_usa_custo_medio_ponderado()
    {
        var (db, s, fin) = Criar();
        var l1 = await CompraNoCaixa(db, fin, 400m);
        await s.RegistrarCompraAsync(new NovaCompra(l1.Id, [new NovaCompraItem("Caixa G", 10, 40m)]), "admin");

        var l2 = await CompraNoCaixa(db, fin, 600m);
        await s.RegistrarCompraAsync(new NovaCompra(l2.Id, [new NovaCompraItem("Caixa G", 10, 60m)]), "admin");

        var caixa = (await s.EstoqueAsync()).Itens.Single();
        caixa.Quantidade.Should().Be(20);
        caixa.ValorUnitario.Should().Be(50m);     // (10x40 + 10x60) / 20
    }

    [Fact]
    public async Task Compra_recusa_lancamento_de_outra_categoria()
    {
        var (db, s, fin) = Criar();
        var l = await CompraNoCaixa(db, fin, categoria: "Marketing e Tráfego");

        await FluentActions.Awaiting(() => s.RegistrarCompraAsync(Repartido(l.Id), "admin"))
            .Should().ThrowAsync<ArgumentException>().WithMessage("*Embalagens e Papelaria*");
    }

    [Fact]
    public async Task Compra_recusa_repartir_o_mesmo_lancamento_duas_vezes()
    {
        var (db, s, fin) = Criar();
        var l = await CompraNoCaixa(db, fin);
        await s.RegistrarCompraAsync(Repartido(l.Id), "admin");

        await FluentActions.Awaiting(() => s.RegistrarCompraAsync(Repartido(l.Id), "admin"))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("*ja foi repartido*");
    }

    [Fact]
    public async Task Compra_recusa_soma_maior_que_o_lancamento()
    {
        var (db, s, fin) = Criar();
        var l = await CompraNoCaixa(db, fin, 500m);

        await FluentActions.Awaiting(() => s.RegistrarCompraAsync(Repartido(l.Id), "admin"))
            .Should().ThrowAsync<ArgumentException>().WithMessage("*passa do valor do lancamento*");
    }

    [Fact]
    public async Task Compra_aceita_repartir_menos_que_o_lancamento()
    {
        var (db, s, fin) = Criar();
        var l = await CompraNoCaixa(db, fin, 800m);

        await s.RegistrarCompraAsync(new NovaCompra(l.Id, [new NovaCompraItem("Caixa G", 10, 40m)]), "admin");

        (await s.EstoqueAsync()).ValorTotal.Should().Be(400m);
    }

    [Fact]
    public async Task Lancamento_repartido_sai_da_lista_de_pendentes()
    {
        var (db, s, fin) = Criar();
        var l = await CompraNoCaixa(db, fin);
        (await s.LancamentosDisponiveisAsync()).Should().ContainSingle(x => x.Id == l.Id);

        await s.RegistrarCompraAsync(Repartido(l.Id), "admin");

        (await s.LancamentosDisponiveisAsync()).Should().BeEmpty();
    }

    // ---------------- Uso ----------------

    [Fact]
    public async Task Uso_baixa_o_estoque_e_registra_o_custo()
    {
        var (db, s, fin) = Criar();
        var l = await CompraNoCaixa(db, fin);
        await s.RegistrarCompraAsync(Repartido(l.Id), "admin");
        var itens = (await s.EstoqueAsync()).Itens;
        var caixaG = itens.Single(i => i.Nome == "Caixa G");
        var sacola = itens.Single(i => i.Nome == "Sacola PP");

        await s.RegistrarUsoAsync(new NovoUso(Hoje,
            [new NovoUsoItem(caixaG.Id, 5), new NovoUsoItem(sacola.Id, 2)], null), "admin");

        var depois = (await s.EstoqueAsync()).Itens;
        depois.Single(i => i.Nome == "Caixa G").Quantidade.Should().Be(5);
        depois.Single(i => i.Nome == "Sacola PP").Quantidade.Should().Be(8);

        var uso = (await s.UsosAsync(null, null)).Single();
        uso.Total.Should().Be(240m);              // 5x40 + 2x20
        uso.Itens.Should().HaveCount(2);
    }

    [Fact]
    public async Task Uso_sem_saldo_e_recusado_e_nao_mexe_no_estoque()
    {
        var (db, s, fin) = Criar();
        var l = await CompraNoCaixa(db, fin);
        await s.RegistrarCompraAsync(Repartido(l.Id), "admin");
        var caixaG = (await s.EstoqueAsync()).Itens.Single(i => i.Nome == "Caixa G");

        await FluentActions.Awaiting(() => s.RegistrarUsoAsync(new NovoUso(Hoje, [new NovoUsoItem(caixaG.Id, 11)], null), "admin"))
            .Should().ThrowAsync<ArgumentException>().WithMessage("*Saldo insuficiente*Caixa G*");

        (await s.EstoqueAsync()).Itens.Single(i => i.Nome == "Caixa G").Quantidade.Should().Be(10);
    }

    [Fact]
    public async Task Uso_no_futuro_e_recusado()
    {
        var (db, s, fin) = Criar();
        var l = await CompraNoCaixa(db, fin);
        await s.RegistrarCompraAsync(Repartido(l.Id), "admin");
        var caixaG = (await s.EstoqueAsync()).Itens.First();

        await FluentActions.Awaiting(() => s.RegistrarUsoAsync(new NovoUso(Hoje.AddDays(1), [new NovoUsoItem(caixaG.Id, 1)], null), "admin"))
            .Should().ThrowAsync<ArgumentException>().WithMessage("*futuro*");
    }

    /// <summary>
    /// O valor fica congelado no uso: uma compra mais cara depois nao pode reescrever o custo de um dia fechado.
    /// </summary>
    [Fact]
    public async Task Compra_posterior_nao_muda_o_custo_de_um_uso_ja_lancado()
    {
        var (db, s, fin) = Criar();
        var l1 = await CompraNoCaixa(db, fin, 400m);
        await s.RegistrarCompraAsync(new NovaCompra(l1.Id, [new NovaCompraItem("Caixa G", 10, 40m)]), "admin");
        var caixa = (await s.EstoqueAsync()).Itens.Single();
        await s.RegistrarUsoAsync(new NovoUso(Hoje, [new NovoUsoItem(caixa.Id, 2)], null), "admin");

        var l2 = await CompraNoCaixa(db, fin, 600m);
        await s.RegistrarCompraAsync(new NovaCompra(l2.Id, [new NovaCompraItem("Caixa G", 10, 60m)]), "admin");

        (await s.UsosAsync(null, null)).Single().Total.Should().Be(80m);   // 2 x 40, nao 2 x 50
    }

    [Fact]
    public async Task Desfazer_uso_devolve_as_unidades_ao_estoque()
    {
        var (db, s, fin) = Criar();
        var l = await CompraNoCaixa(db, fin);
        await s.RegistrarCompraAsync(Repartido(l.Id), "admin");
        var caixaG = (await s.EstoqueAsync()).Itens.Single(i => i.Nome == "Caixa G");
        var uso = await s.RegistrarUsoAsync(new NovoUso(Hoje, [new NovoUsoItem(caixaG.Id, 4)], null), "admin");

        (await s.ExcluirUsoAsync(uso.Id)).Should().BeTrue();

        (await s.EstoqueAsync()).Itens.Single(i => i.Nome == "Caixa G").Quantidade.Should().Be(10);
        (await s.UsosAsync(null, null)).Should().BeEmpty();
    }

    // ---------------- Custo que chega na margem ----------------

    /// <summary>
    /// A regra que a tela "Por pedido" mostra: o custo do dia e dividido por igual entre os pedidos daquele
    /// dia, e pedido de outro dia nao leva nada.
    /// </summary>
    [Fact]
    public async Task Margem_divide_o_custo_do_dia_por_igual_entre_os_pedidos_do_dia()
    {
        var (db, s, fin) = Criar();
        var l = await CompraNoCaixa(db, fin);
        await s.RegistrarCompraAsync(Repartido(l.Id), "admin");
        var caixaG = (await s.EstoqueAsync()).Itens.Single(i => i.Nome == "Caixa G");

        var canal = new Canal { Nome = "Shopee", Tipo = "m" };
        db.Canais.Add(canal);
        var prod = new Produto { Sku = "S", Nome = "Produto", PrecoCusto = 10m };
        db.Produtos.Add(prod);
        await db.SaveChangesAsync();

        // Dois pedidos hoje, um ontem.
        foreach (var (numero, quando) in new[] { ("A", Agora), ("B", Agora), ("C", Agora.AddDays(-1)) })
            db.Pedidos.Add(new Pedido
            {
                Origem = OrigemPedido.Local, Canal = canal, Data = quando, Situacao = "Atendido", Numero = numero,
                TotalProdutos = 100m, TotalFrete = 0m, Total = 100m,
                Itens = [new PedidoItem { ProdutoId = prod.Id, Quantidade = 1, ValorUnitario = 100m, CustoUnitario = 10m }],
            });
        await db.SaveChangesAsync();

        // 4 caixas G a R$ 40 = R$ 160 usados hoje.
        await s.RegistrarUsoAsync(new NovoUso(Hoje, [new NovoUsoItem(caixaG.Id, 4)], null), "admin");

        var linhas = await new MargemService(db).PorPedidoAsync(new Periodo(Hoje.AddDays(-5), Hoje));

        linhas.Should().HaveCount(3);
        linhas.Single(x => x.Numero == "A").Embalagem.Should().Be(80m);   // 160 / 2 pedidos do dia
        linhas.Single(x => x.Numero == "B").Embalagem.Should().Be(80m);
        linhas.Single(x => x.Numero == "C").Embalagem.Should().Be(0m);    // outro dia, sem uso lancado
    }

    [Fact]
    public async Task Custo_por_dia_soma_o_que_foi_usado_e_ignora_fora_do_periodo()
    {
        var (db, s, fin) = Criar();
        var l = await CompraNoCaixa(db, fin);
        await s.RegistrarCompraAsync(Repartido(l.Id), "admin");
        var caixaG = (await s.EstoqueAsync()).Itens.Single(i => i.Nome == "Caixa G");
        await s.RegistrarUsoAsync(new NovoUso(Hoje, [new NovoUsoItem(caixaG.Id, 3)], null), "admin");
        await s.RegistrarUsoAsync(new NovoUso(Hoje.AddDays(-10), [new NovoUsoItem(caixaG.Id, 2)], null), "admin");

        var porDia = await EmbalagemService.CustoPorDiaAsync(db, new Periodo(Hoje.AddDays(-1), Hoje));

        porDia.Should().ContainKey(Hoje).WhoseValue.Should().Be(120m);     // 3 x 40
        porDia.Should().HaveCount(1);                                      // o uso de 10 dias atras ficou fora
    }
}
