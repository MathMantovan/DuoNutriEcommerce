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

    // ---------------- Trava do lancamento ----------------

    /// <summary>
    /// Repartido o lancamento, ele vira a origem daquele estoque. Mexer nele deixaria o inventario sem lastro,
    /// entao a recusa vem com mensagem, nao como erro de chave estrangeira do banco.
    /// </summary>
    [Fact]
    public async Task Lancamento_repartido_nao_pode_ser_excluido()
    {
        var (db, s, fin) = Criar();
        var l = await CompraNoCaixa(db, fin);
        await s.RegistrarCompraAsync(Repartido(l.Id), "admin");

        var erro = await FluentActions.Awaiting(() => fin.ExcluirAsync(l.Id)).Should().ThrowAsync<InvalidOperationException>();
        erro.WithMessage("*nao pode ser excluido*Embalagem*");
        (await db.Lancamentos.CountAsync(x => x.Id == l.Id)).Should().Be(1);
    }

    [Fact]
    public async Task Lancamento_repartido_nao_pode_ser_alterado()
    {
        var (db, s, fin) = Criar();
        var l = await CompraNoCaixa(db, fin);
        await s.RegistrarCompraAsync(Repartido(l.Id), "admin");
        var novo = new NovoLancamento(Hoje, l.CategoriaId, "outro valor", null, 50m, StatusLancamento.Pago, null);

        await FluentActions.Awaiting(() => fin.AtualizarAsync(l.Id, novo))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("*nao pode ser alterado*");
        (await db.Lancamentos.AsNoTracking().FirstAsync(x => x.Id == l.Id)).Valor.Should().Be(800m);
    }

    [Fact]
    public async Task Lancamento_ainda_nao_repartido_continua_editavel_e_excluivel()
    {
        var (db, _, fin) = Criar();
        var l = await CompraNoCaixa(db, fin);

        (await fin.ExcluirAsync(l.Id)).Should().BeTrue();
        (await db.Lancamentos.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Lista_do_caixa_marca_o_lancamento_que_virou_estoque()
    {
        var (db, s, fin) = Criar();
        var repartido = await CompraNoCaixa(db, fin);
        var solto = await CompraNoCaixa(db, fin, 150m);
        await s.RegistrarCompraAsync(Repartido(repartido.Id), "admin");

        var pagina = await fin.ListarAsync(Hoje, Hoje, null, null, 1, 50);

        pagina.Itens.Single(x => x.Id == repartido.Id).EmEmbalagem.Should().BeTrue();
        pagina.Itens.Single(x => x.Id == solto.Id).EmEmbalagem.Should().BeFalse();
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
                // C nao tem descricao gravada: a linha cai no SKU em vez de ficar sem identificacao.
                Itens = [new PedidoItem
                {
                    ProdutoId = prod.Id, Sku = "SKU-W", Descricao = numero == "C" ? "" : "Whey 900g",
                    Quantidade = 1, ValorUnitario = 100m, CustoUnitario = 10m,
                }],
            });
        await db.SaveChangesAsync();

        // 4 caixas G a R$ 40 = R$ 160 usados hoje.
        await s.RegistrarUsoAsync(new NovoUso(Hoje, [new NovoUsoItem(caixaG.Id, 4)], null), "admin");

        var linhas = await new MargemService(db).PorPedidoAsync(new Periodo(Hoje.AddDays(-5), Hoje));

        linhas.Should().HaveCount(3);
        linhas.Single(x => x.Numero == "A").Embalagem.Should().Be(80m);   // 160 / 2 pedidos do dia
        linhas.Single(x => x.Numero == "B").Embalagem.Should().Be(80m);
        linhas.Single(x => x.Numero == "C").Embalagem.Should().Be(0m);    // outro dia, sem uso lancado

        // A coluna Pedido mostra o nome do item, nao o id.
        linhas.Single(x => x.Numero == "A").Itens.Should().Equal("Whey 900g");
        linhas.Single(x => x.Numero == "C").Itens.Should().Equal("SKU-W");
    }

    // ---------------- Pedidos do dia (grid do modal de uso) ----------------

    /// <summary>
    /// O grid do modal mostra o mesmo conjunto que a margem usa para dividir o custo do dia: pedidos validos
    /// daquele dia, com cliente e itens.
    /// </summary>
    [Fact]
    public async Task Pedidos_do_dia_traz_cliente_e_itens_so_do_dia_e_sem_cancelados()
    {
        var (db, s, _) = Criar();
        var canal = new Canal { Nome = "Shopee", Tipo = "m" };
        db.Canais.Add(canal);
        await db.SaveChangesAsync();

        Pedido Novo(string numero, DateTimeOffset quando, string situacao, string? cliente, params (string desc, decimal qtd)[] itens) => new()
        {
            Origem = OrigemPedido.Local, Canal = canal, Data = quando, Situacao = situacao, Numero = numero, Cliente = cliente,
            TotalProdutos = 100m, Total = 100m,
            Itens = itens.Select(i => new PedidoItem { Sku = "SKU", Descricao = i.desc, Quantidade = i.qtd, ValorUnitario = 50m }).ToList(),
        };
        db.Pedidos.AddRange(
            Novo("A", Agora.AddHours(-2), "Atendido", "Ana Prado", ("Creatina 300g", 2m), ("Whey 900g", 1m)),
            Novo("B", Agora, "Atendido", null, ("Pre-treino", 1m)),
            Novo("CANCELADO", Agora, "Cancelado", "Carla", ("Creatina 300g", 1m)),
            Novo("ONTEM", Agora.AddDays(-1), "Atendido", "Bruno", ("Whey 900g", 1m)));
        await db.SaveChangesAsync();

        var pedidos = await s.PedidosDoDiaAsync(Hoje);

        pedidos.Select(p => p.Numero).Should().Equal("A", "B");            // em ordem de horario, sem cancelado e sem outro dia
        var a = pedidos[0];
        a.Cliente.Should().Be("Ana Prado");
        a.Canal.Should().Be("Shopee");
        a.Itens.Select(i => (i.Nome, i.Quantidade)).Should().Equal(("Creatina 300g", 2m), ("Whey 900g", 1m));
        pedidos[1].Cliente.Should().BeNull();                              // a tela mostra "Sem nome"
    }

    [Fact]
    public async Task Pedidos_do_dia_sem_pedido_devolve_lista_vazia()
    {
        var (_, s, _) = Criar();
        (await s.PedidosDoDiaAsync(Hoje)).Should().BeEmpty();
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
