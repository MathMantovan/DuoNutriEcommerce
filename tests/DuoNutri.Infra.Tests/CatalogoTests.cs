using Microsoft.EntityFrameworkCore;
using DuoNutri.Core;
using DuoNutri.Infra.Bling;
using DuoNutri.Infra.Data;
using DuoNutri.Infra.Services;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace DuoNutri.Infra.Tests;

public class CatalogoCoreTests
{
    [Theory]
    [InlineData(10, 2, 3, 5)]
    [InlineData(10, 2, 9, 0)]      // reservas maiores que o saldo nunca ficam negativas
    [InlineData(5.9, 0, 0, 5)]     // saldo fracionado arredonda para baixo
    [InlineData(0, 3, 0, 0)]
    public void Disponivel_desconta_seguranca_e_reservas(double saldo, int seg, int res, int esperado) =>
        EstoqueVitrine.Disponivel((decimal)saldo, seg, res).Should().Be(esperado);

    [Theory]
    [InlineData("Pré-treino", "pre-treino")]
    [InlineData("Whey Protein  Isolado!", "whey-protein-isolado")]
    [InlineData("Ômega 3", "omega-3")]
    public void Slug_remove_acentos_e_simbolos(string entrada, string esperado) =>
        Slug.De(entrada).Should().Be(esperado);
}

public class CatalogoServiceTests
{
    private static (AppDbContext db, CatalogoService s) Novo()
    {
        var db = Infra.NovoDb();
        return (db, new CatalogoService(db, TimeProvider.System));
    }
    private static ProdutoInput Prod(string nome = "Whey Isolado", bool pub = true) =>
        new(nome, null, "desc", "DUO", "proteina", null, null, pub);
    private static SkuInput Sku(string cod = "DN-001", decimal preco = 100m) =>
        new(cod, "900 g", preco, null, 2, 0, null, 1100, 20, 10, 10, 40m);

    [Fact]
    public async Task Cria_produto_com_slug_unico()
    {
        var (_, s) = Novo();
        var p = await s.CriarAsync(Prod());
        p.Slug.Should().Be("whey-isolado");
        var act = () => s.CriarAsync(Prod());
        await act.Should().ThrowAsync<ArgumentException>().WithMessage("*slug*");
    }

    [Fact]
    public async Task Cria_sku_pendente_de_envio_ao_bling_e_rejeita_codigo_duplicado()
    {
        var (db, s) = Novo();
        var p = await s.CriarAsync(Prod());
        var (sku, produto) = await s.CriarSkuAsync(p.Id, Sku());
        produto.StatusBling.Should().Be(StatusBling.Pendente);
        produto.BlingId.Should().BeNull();
        sku.Preco.Should().Be(100m);
        (await db.Produtos.CountAsync()).Should().Be(1);
        var act = () => s.CriarSkuAsync(p.Id, Sku());
        await act.Should().ThrowAsync<ArgumentException>().WithMessage("*codigo*");
    }

    [Fact]
    public async Task Valida_preco_e_preco_de()
    {
        var (_, s) = Novo();
        var p = await s.CriarAsync(Prod());
        (await FluentActions.Awaiting(() => s.CriarSkuAsync(p.Id, Sku(preco: 0))).Should().ThrowAsync<ArgumentException>()).Which.Message.Should().Contain("Preco");
        var invalido = Sku("DN-009") with { PrecoDe = 50m };
        await FluentActions.Awaiting(() => s.CriarSkuAsync(p.Id, invalido)).Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task Loja_so_mostra_publicados_e_calcula_disponivel_com_seguranca_e_reserva()
    {
        var (db, s) = Novo();
        var pub = await s.CriarAsync(Prod("Publicado"));
        var rascunho = await s.CriarAsync(Prod("Rascunho", pub: false));
        var (_, produto) = await s.CriarSkuAsync(pub.Id, Sku("A-1"));
        await s.CriarSkuAsync(rascunho.Id, Sku("B-1"));
        db.EstoqueSaldos.Add(new EstoqueSaldo { ProdutoId = produto.Id, Saldo = 10 });
        db.ReservasEstoque.Add(new ReservaEstoque { ProdutoId = produto.Id, Quantidade = 3, ExpiraEm = DateTimeOffset.UtcNow.AddMinutes(10) });
        db.ReservasEstoque.Add(new ReservaEstoque { ProdutoId = produto.Id, Quantidade = 4, ExpiraEm = DateTimeOffset.UtcNow.AddMinutes(-1) }); // expirada: ignorada
        await db.SaveChangesAsync();

        (await s.ListarLojaAsync(null)).Should().ContainSingle(x => x.Slug == "publicado");
        (await s.ObterLojaAsync("rascunho")).Should().BeNull();
        var det = await s.ObterLojaAsync("publicado");
        det!.Variantes.Should().ContainSingle().Which.Disponivel.Should().Be(5);   // 10 - 2 (seguranca) - 3 (reserva)
    }
}

public class CatalogoJobsTests
{
    private static async Task<(AppDbContext db, int produtoId)> Cenario()
    {
        var db = Infra.NovoDb();
        var s = new CatalogoService(db, TimeProvider.System);
        var p = await s.CriarAsync(new("Creatina", null, "", "DUO", "creatina", null, null, true));
        var (_, produto) = await s.CriarSkuAsync(p.Id, new("DN-002", "300 g", 89.9m, null, 0, 0, "7890000000001", 400, 10, 10, 10, null));
        return (db, produto.Id);
    }
    private static CatalogoJobs Job(AppDbContext db, ClienteBlingFake f, bool readOnly) =>
        new(db, f, Options.Create(new BlingOptions { ReadOnly = readOnly }), TimeProvider.System, NullLogger<CatalogoJobs>.Instance);

    [Fact]
    public async Task Envia_ao_bling_e_e_idempotente()
    {
        var (db, id) = await Cenario();
        var fake = new ClienteBlingFake();
        var job = Job(db, fake, readOnly: false);
        await job.EnviarSku(id);
        await job.EnviarSku(id);
        fake.ProdutosCriados.Should().ContainSingle().Which.Should().Match<BlingProdutoNovo>(p => p.Codigo == "DN-002" && p.Preco == 89.9m && p.Gtin == "7890000000001");
        var p = await db.Produtos.FindAsync(id);
        p!.BlingId.Should().NotBeNull(); p.StatusBling.Should().Be(StatusBling.Ok);
    }

    [Fact]
    public async Task Somente_leitura_nao_envia()
    {
        var (db, id) = await Cenario();
        var fake = new ClienteBlingFake();
        await Job(db, fake, readOnly: true).EnviarSku(id);
        fake.ProdutosCriados.Should().BeEmpty();
        (await db.Produtos.FindAsync(id))!.StatusBling.Should().Be(StatusBling.Pendente);
    }

    [Fact]
    public async Task Falha_do_bling_marca_erro_e_propaga_para_retry()
    {
        var (db, id) = await Cenario();
        var fake = new ClienteBlingFake { FalharAoCriar = true };
        await FluentActions.Awaiting(() => Job(db, fake, false).EnviarSku(id)).Should().ThrowAsync<BlingException>();
        var p = await db.Produtos.FindAsync(id);
        p!.StatusBling.Should().Be(StatusBling.Erro); p.BlingErro.Should().Contain("fora do ar");
    }
}
