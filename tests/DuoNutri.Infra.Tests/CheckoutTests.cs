using System.Security.Cryptography;
using System.Text;
using DuoNutri.Core;
using DuoNutri.Infra.Bling;
using DuoNutri.Infra.Data;
using DuoNutri.Infra.Email;
using DuoNutri.Infra.Pagamentos;
using DuoNutri.Infra.Services;
using FluentAssertions;
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace DuoNutri.Infra.Tests;

public class JobsFake : IBackgroundJobClient
{
    public List<Job> Criados { get; } = [];
    public string Create(Job job, IState state) { Criados.Add(job); return Guid.NewGuid().ToString(); }
    public bool ChangeState(string jobId, IState state, string expectedState) => true;
}

public class EmailFake : IEmailSender
{
    public List<(string para, string assunto)> Enviados { get; } = [];
    public Task EnviarAsync(string para, string assunto, string corpo, CancellationToken ct = default) { Enviados.Add((para, assunto)); return Task.CompletedTask; }
}

public class RelogioMutavel(DateTimeOffset inicio) : TimeProvider
{
    public DateTimeOffset Agora { get; set; } = inicio;
    public override DateTimeOffset GetUtcNow() => Agora;
}

public class CheckoutBase
{
    protected const string CpfOk = "529.982.247-25";
    protected ServiceProvider Sp = null!;
    protected FakePaymentGateway Gw = new();
    protected ClienteBlingFake Bling = new();
    protected JobsFake Jobs = new();
    protected EmailFake Mail = new();
    protected RelogioMutavel Relogio = new(new DateTimeOffset(2026, 11, 28, 15, 0, 0, TimeSpan.Zero));
    protected int ProdutoId;
    protected int SkuId;

    protected async Task<IServiceScope> Preparar(bool readOnly = false, decimal saldo = 10, long? blingId = 777, decimal preco = 100m, int seguranca = 1)
    {
        Sp = Infra.Container(cfg: new() { ["Bling:ReadOnly"] = readOnly.ToString(), ["Frete:Valor"] = "20", ["Frete:GratisAcima"] = "500" }, ajustar: s =>
        {
            s.RemoveAll<IPaymentGateway>(); s.AddSingleton<IPaymentGateway>(Gw);
            s.RemoveAll<IBlingClient>(); s.AddSingleton<IBlingClient>(Bling);
            s.RemoveAll<IBackgroundJobClient>(); s.AddSingleton<IBackgroundJobClient>(Jobs);
            s.RemoveAll<IEmailSender>(); s.AddSingleton<IEmailSender>(Mail);
            s.RemoveAll<TimeProvider>(); s.AddSingleton<TimeProvider>(Relogio);
        });
        var scope = Sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var cat = scope.ServiceProvider.GetRequiredService<CatalogoService>();
        var p = await cat.CriarAsync(new("Whey", null, "", "DUO", "proteina", null, null, true));
        var (sku, prod) = await cat.CriarSkuAsync(p.Id, new("DN-1", "900 g", preco, null, seguranca, 0, null, 1000, 10, 10, 10, null));
        prod.BlingId = blingId; prod.StatusBling = StatusBling.Ok;
        db.EstoqueSaldos.Add(new EstoqueSaldo { ProdutoId = prod.Id, Saldo = saldo });
        await db.SaveChangesAsync();
        ProdutoId = prod.Id; SkuId = sku.Id;
        if (blingId is not null) Bling.Saldos.Add(new BlingSaldo { Produto = new BlingRef { Id = blingId }, SaldoFisicoTotal = saldo });
        return scope;
    }

    protected CheckoutRequest Req(int qtd = 1, string metodo = "pix", string cpf = CpfOk, string? token = null) => new(
        [new(SkuId, qtd)], new("Maria Souza", "maria@exemplo.com", cpf, "11999999999"),
        new("01310100", "Av Paulista", "1000", null, "Bela Vista", "Sao Paulo", "SP"), new(metodo, token, 1, "visa", null));

    protected static async Task<int> Disponivel(IServiceScope sc, int produtoId) =>
        (await sc.ServiceProvider.GetRequiredService<CatalogoService>().DisponiveisAsync([produtoId]))[produtoId];
}

public class CheckoutTests : CheckoutBase
{
    [Fact]
    public async Task Pix_reserva_estoque_calcula_total_no_servidor_e_devolve_codigo()
    {
        using var sc = await Preparar(saldo: 10, seguranca: 1);
        var s = sc.ServiceProvider.GetRequiredService<CheckoutService>();
        var r = await s.CriarAsync(Req(qtd: 2));
        r.Subtotal.Should().Be(200m); r.Frete.Should().Be(20m); r.Total.Should().Be(220m);
        r.Status.Should().Be(StatusPedidoLoja.AguardandoPagamento);
        r.Pix!.CopiaECola.Should().StartWith("00020126");
        (await Disponivel(sc, ProdutoId)).Should().Be(7);      // 10 - 1 (seguranca) - 2 (reserva)
        Mail.Enviados.Should().ContainSingle(e => e.assunto.Contains("recebido"));
    }

    [Fact]
    public async Task Frete_gratis_acima_do_limite()
    {
        using var sc = await Preparar(preco: 300m);
        var r = await sc.ServiceProvider.GetRequiredService<CheckoutService>().CriarAsync(Req(qtd: 2));
        r.Frete.Should().Be(0m); r.Total.Should().Be(600m);
    }

    [Fact]
    public async Task Estoque_insuficiente_nao_cria_pedido_nem_reserva()
    {
        using var sc = await Preparar(saldo: 3, seguranca: 1);
        var s = sc.ServiceProvider.GetRequiredService<CheckoutService>();
        await FluentActions.Awaiting(() => s.CriarAsync(Req(qtd: 3))).Should().ThrowAsync<EstoqueInsuficienteException>();
        var db = sc.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.PedidosLoja.CountAsync()).Should().Be(0); (await db.ReservasEstoque.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Segunda_compra_enxerga_a_reserva_da_primeira()
    {
        using var sc = await Preparar(saldo: 4, seguranca: 0);
        var s = sc.ServiceProvider.GetRequiredService<CheckoutService>();
        await s.CriarAsync(Req(qtd: 3));
        await FluentActions.Awaiting(() => s.CriarAsync(Req(qtd: 2))).Should().ThrowAsync<EstoqueInsuficienteException>();
        await s.CriarAsync(Req(qtd: 1));
    }

    [Theory]
    [InlineData("111.111.111-11")]
    [InlineData("123")]
    public async Task Rejeita_cpf_invalido(string cpf)
    {
        using var sc = await Preparar();
        await FluentActions.Awaiting(() => sc.ServiceProvider.GetRequiredService<CheckoutService>().CriarAsync(Req(cpf: cpf))).Should().ThrowAsync<ArgumentException>().WithMessage("*CPF*");
    }

    [Fact]
    public async Task Gateway_fora_do_ar_cancela_pedido_e_libera_reserva()
    {
        using var sc = await Preparar(saldo: 5, seguranca: 0);
        Gw.Falhar = true;
        var s = sc.ServiceProvider.GetRequiredService<CheckoutService>();
        await FluentActions.Awaiting(() => s.CriarAsync(Req())).Should().ThrowAsync<PagamentoException>();
        (await sc.ServiceProvider.GetRequiredService<AppDbContext>().PedidosLoja.SingleAsync()).Status.Should().Be(StatusPedidoLoja.Cancelado);
        (await Disponivel(sc, ProdutoId)).Should().Be(5);
    }

    [Fact]
    public async Task Cartao_recusado_cancela_e_libera()
    {
        using var sc = await Preparar(saldo: 5, seguranca: 0);
        var r = await sc.ServiceProvider.GetRequiredService<CheckoutService>().CriarAsync(Req(metodo: "cartao", token: "tok_recusado"));
        r.Status.Should().Be(StatusPedidoLoja.Cancelado);
        (await Disponivel(sc, ProdutoId)).Should().Be(5);
    }

    [Fact]
    public async Task Confirmacao_e_idempotente_e_cria_um_unico_pedido_financeiro()
    {
        using var sc = await Preparar(saldo: 10, seguranca: 0);
        var s = sc.ServiceProvider.GetRequiredService<CheckoutService>();
        var r = await s.CriarAsync(Req(qtd: 2));
        var pagId = Gw.IdPorReferencia(r.Numero)!;
        Gw.Definir(pagId, StatusPagamento.Aprovado);
        (await s.ConfirmarPagamentoAsync(pagId)).resultado.Should().Be(ResultadoConfirmacao.Pago);
        (await s.ConfirmarPagamentoAsync(pagId)).resultado.Should().Be(ResultadoConfirmacao.Pago);
        var db = sc.ServiceProvider.GetRequiredService<AppDbContext>();
        var pedido = await db.Pedidos.Include(p => p.Financeiro).Include(p => p.Itens).SingleAsync();
        pedido.Origem.Should().Be(OrigemPedido.Loja); pedido.Total.Should().Be(220m); pedido.Itens.Should().ContainSingle();
        pedido.Financeiro!.Origem.Should().Be(OrigemFinanceiro.Gateway); pedido.Financeiro.Comissao.Should().BeGreaterThan(0);
        (await db.ReservasEstoque.SingleAsync()).Status.Should().Be(StatusReserva.Confirmada);
        (await Disponivel(sc, ProdutoId)).Should().Be(8);      // continua descontando ate o Bling baixar
    }

    [Fact]
    public async Task Valor_divergente_do_gateway_e_ignorado()
    {
        using var sc = await Preparar();
        var s = sc.ServiceProvider.GetRequiredService<CheckoutService>();
        var r = await s.CriarAsync(Req());
        var db = sc.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.PedidosLoja.SingleAsync()).Total = 1m;     // simula adulteracao: gateway cobra 120, pedido diz 1
        await db.SaveChangesAsync();
        var pagId = Gw.IdPorReferencia(r.Numero)!; Gw.Definir(pagId, StatusPagamento.Aprovado);
        (await s.ConfirmarPagamentoAsync(pagId)).resultado.Should().Be(ResultadoConfirmacao.Ignorado);
        (await db.Pedidos.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Expiracao_cancela_nao_pagos_e_devolve_estoque_e_pagamento_tardio_e_estornado()
    {
        using var sc = await Preparar(saldo: 5, seguranca: 0);
        var s = sc.ServiceProvider.GetRequiredService<CheckoutService>();
        var r = await s.CriarAsync(Req(qtd: 2));
        (await Disponivel(sc, ProdutoId)).Should().Be(3);
        Relogio.Agora = Relogio.Agora.AddMinutes(31);
        (await s.ExpirarAsync()).Should().Be(1);
        (await Disponivel(sc, ProdutoId)).Should().Be(5);
        (await sc.ServiceProvider.GetRequiredService<AppDbContext>().PedidosLoja.SingleAsync()).Status.Should().Be(StatusPedidoLoja.Expirado);

        var pagId = Gw.IdPorReferencia(r.Numero)!; Gw.Definir(pagId, StatusPagamento.Aprovado);
        (await s.ConfirmarPagamentoAsync(pagId)).resultado.Should().Be(ResultadoConfirmacao.Reembolsado);
        Gw.Reembolsados.Should().Contain(pagId);
        (await sc.ServiceProvider.GetRequiredService<AppDbContext>().Pedidos.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Consulta_publica_exige_token()
    {
        using var sc = await Preparar();
        var s = sc.ServiceProvider.GetRequiredService<CheckoutService>();
        var r = await s.CriarAsync(Req());
        (await s.ObterPublicoAsync(r.Numero, r.Token))!.Status.Should().Be(StatusPedidoLoja.AguardandoPagamento);
        (await s.ObterPublicoAsync(r.Numero, "errado")).Should().BeNull();
    }
}

public class CheckoutBlingTests : CheckoutBase
{
    private async Task<(CheckoutService s, CheckoutJobs j, string numero)> Pago(IServiceScope sc, int qtd = 2)
    {
        var s = sc.ServiceProvider.GetRequiredService<CheckoutService>();
        var r = await s.CriarAsync(Req(qtd));
        var pagId = Gw.IdPorReferencia(r.Numero)!; Gw.Definir(pagId, StatusPagamento.Aprovado);
        await s.ConfirmarPagamentoAsync(pagId);
        return (s, sc.ServiceProvider.GetRequiredService<CheckoutJobs>(), r.Numero);
    }

    [Fact]
    public async Task Envia_pedido_ao_bling_vincula_id_e_libera_reserva()
    {
        using var sc = await Preparar(saldo: 10);
        var (_, j, num) = await Pago(sc);
        var db = sc.ServiceProvider.GetRequiredService<AppDbContext>();
        var pl = await db.PedidosLoja.SingleAsync();
        await j.EnviarAoBling(pl.Id);
        await j.EnviarAoBling(pl.Id);      // idempotente
        Bling.PedidosCriados.Should().ContainSingle();
        var enviado = Bling.PedidosCriados[0];
        enviado.NumeroLoja.Should().Be(num); enviado.Frete.Should().Be(20m); enviado.Itens.Should().ContainSingle().Which.Quantidade.Should().Be(2);
        enviado.Contato.Documento.Should().Be("52998224725");
        db.ChangeTracker.Clear();
        (await db.PedidosLoja.SingleAsync()).BlingStatus.Should().Be(StatusBling.Ok);
        (await db.Pedidos.SingleAsync()).BlingId.Should().NotBeNull();
        (await db.ReservasEstoque.SingleAsync()).Status.Should().Be(StatusReserva.Liberada);
    }

    [Fact]
    public async Task Sem_saldo_no_bling_estorna_e_cancela()
    {
        using var sc = await Preparar(saldo: 10);
        var (_, j, _) = await Pago(sc, qtd: 3);
        Bling.Saldos[0].SaldoFisicoTotal = 1;           // alguem vendeu no marketplace nesse meio tempo
        var db = sc.ServiceProvider.GetRequiredService<AppDbContext>();
        await j.EnviarAoBling((await db.PedidosLoja.SingleAsync()).Id);
        Bling.PedidosCriados.Should().BeEmpty();
        Gw.Reembolsados.Should().ContainSingle();
        db.ChangeTracker.Clear();
        (await db.PedidosLoja.SingleAsync()).Status.Should().Be(StatusPedidoLoja.Reembolsado);
        (await db.Pedidos.SingleAsync()).Situacao.Should().Contain("Cancelado");
        Mail.Enviados.Should().Contain(e => e.assunto.Contains("indisponivel"));
    }

    [Fact]
    public async Task Somente_leitura_nao_envia_ao_bling()
    {
        using var sc = await Preparar(readOnly: true);
        var (_, j, _) = await Pago(sc);
        var db = sc.ServiceProvider.GetRequiredService<AppDbContext>();
        await j.EnviarAoBling((await db.PedidosLoja.SingleAsync()).Id);
        Bling.PedidosCriados.Should().BeEmpty();
        (await db.PedidosLoja.SingleAsync()).BlingErro.Should().Contain("somente leitura");
    }

    [Fact]
    public async Task Falha_do_bling_marca_erro_e_propaga_para_retry()
    {
        using var sc = await Preparar();
        var (_, j, _) = await Pago(sc);
        Bling.FalharAoCriar = true;
        var db = sc.ServiceProvider.GetRequiredService<AppDbContext>();
        await FluentActions.Awaiting(async () => await j.EnviarAoBling((await db.PedidosLoja.SingleAsync()).Id)).Should().ThrowAsync<BlingException>();
        (await db.PedidosLoja.SingleAsync()).BlingStatus.Should().Be(StatusBling.Erro);
    }

    [Fact]
    public async Task Sku_sem_vinculo_com_bling_aguarda_retry()
    {
        using var sc = await Preparar(blingId: null);
        var (_, j, _) = await Pago(sc);
        var db = sc.ServiceProvider.GetRequiredService<AppDbContext>();
        await FluentActions.Awaiting(async () => await j.EnviarAoBling((await db.PedidosLoja.SingleAsync()).Id)).Should().ThrowAsync<InvalidOperationException>();
        Bling.PedidosCriados.Should().BeEmpty();
    }

    [Fact]
    public async Task Pedido_da_loja_entra_no_financeiro_como_receita_do_canal_loja()
    {
        using var sc = await Preparar();
        await Pago(sc);
        var fin = sc.ServiceProvider.GetRequiredService<FinanceiroService>();
        await fin.SincronizarLancamentosDePedidosAsync();
        var db = sc.ServiceProvider.GetRequiredService<AppDbContext>();
        var entrada = await db.Lancamentos.Include(l => l.Categoria).SingleAsync(l => l.Tipo == TipoLancamento.Entrada);
        entrada.Valor.Should().Be(200m); entrada.Categoria!.Nome.Should().Be("Loja Própria"); entrada.Status.Should().Be(StatusLancamento.Pago);
        (await db.Lancamentos.AnyAsync(l => l.Tipo == TipoLancamento.Saida)).Should().BeTrue();   // taxa do gateway
    }
}

public class MercadoPagoTests
{
    private static string Assinar(string segredo, string id, string reqId, string ts) =>
        Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(segredo), Encoding.UTF8.GetBytes($"id:{id};request-id:{reqId};ts:{ts};"))).ToLowerInvariant();

    [Fact]
    public void Assinatura_valida_e_adulterada()
    {
        var v1 = Assinar("segredo", "123", "req-1", "1700000000");
        MercadoPagoGateway.AssinaturaValida($"ts=1700000000,v1={v1}", "req-1", "123", "segredo").Should().BeTrue();
        MercadoPagoGateway.AssinaturaValida($"ts=1700000000,v1={v1}", "req-1", "124", "segredo").Should().BeFalse();
        MercadoPagoGateway.AssinaturaValida($"ts=1700000000,v1={v1}", "req-1", "123", "outro").Should().BeFalse();
        MercadoPagoGateway.AssinaturaValida(null, "req-1", "123", "segredo").Should().BeFalse();
        MercadoPagoGateway.AssinaturaValida($"ts=1700000000,v1={v1}", "req-1", "123", "").Should().BeFalse();
    }

    [Theory]
    [InlineData("approved", StatusPagamento.Aprovado)]
    [InlineData("rejected", StatusPagamento.Rejeitado)]
    [InlineData("cancelled", StatusPagamento.Cancelado)]
    [InlineData("refunded", StatusPagamento.Reembolsado)]
    [InlineData("pending", StatusPagamento.Pendente)]
    [InlineData("in_process", StatusPagamento.Pendente)]
    public void Mapeia_status(string mp, StatusPagamento esperado) => MercadoPagoGateway.Mapear(mp).Should().Be(esperado);

    [Theory]
    [InlineData("529.982.247-25", true)]
    [InlineData("52998224725", true)]
    [InlineData("529.982.247-24", false)]
    [InlineData("000.000.000-00", false)]
    [InlineData("", false)]
    public void Valida_cpf(string cpf, bool ok) => Documento.CpfValido(cpf).Should().Be(ok);
}

/// <summary>Prova a corrida de estoque contra Postgres real (FOR UPDATE). Pulado sem TEST_PG_CONNECTION.</summary>
public class CheckoutConcorrenciaTests
{
    [SkippableFact]
    public async Task Checkouts_simultaneos_pela_ultima_unidade_so_um_vence()
    {
        var cs = Environment.GetEnvironmentVariable(Docker.VarConexao);
        Skip.If(string.IsNullOrEmpty(cs), "Requer Postgres real (TEST_PG_CONNECTION).");
        var banco = new Npgsql.NpgsqlConnectionStringBuilder(cs) { Database = $"dn_conc_{Guid.NewGuid():N}"[..20] }.ConnectionString;
        var gw = new FakePaymentGateway();
        using var sp = Infra.Container(cfg: new() { ["Bling:ReadOnly"] = "false" }, ajustar: s =>
        {
            s.RemoveAll<DbContextOptions<AppDbContext>>();
            s.RemoveAll<Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptionsConfiguration<AppDbContext>>();
            s.RemoveAll<AppDbContext>();
            s.AddDbContext<AppDbContext>(o => o.UseNpgsql(banco));
            s.RemoveAll<IPaymentGateway>(); s.AddSingleton<IPaymentGateway>(gw);
            s.RemoveAll<IEmailSender>(); s.AddSingleton<IEmailSender>(new EmailFake());
        });
        int skuId;
        using (var sc = sp.CreateScope())
        {
            var db = sc.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Database.MigrateAsync();
            var cat = sc.ServiceProvider.GetRequiredService<CatalogoService>();
            var p = await cat.CriarAsync(new("Whey", null, "", "DUO", "proteina", null, null, true));
            var (sku, prod) = await cat.CriarSkuAsync(p.Id, new("DN-C", "900 g", 100m, null, 0, 0, null, null, null, null, null, null));
            db.EstoqueSaldos.Add(new EstoqueSaldo { ProdutoId = prod.Id, Saldo = 1 });
            await db.SaveChangesAsync();
            skuId = sku.Id;
        }
        try
        {
            var req = new CheckoutRequest([new(skuId, 1)], new("Maria Souza", "m@e.com", "529.982.247-25", null),
                new("01310100", "Av Paulista", "1", null, "Bela Vista", "Sao Paulo", "SP"), new("pix", null, 1, null, null));
            var resultados = await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
            {
                using var sc = sp.CreateScope();
                try { await sc.ServiceProvider.GetRequiredService<CheckoutService>().CriarAsync(req); return true; }
                catch (EstoqueInsuficienteException) { return false; }
            }));
            resultados.Count(x => x).Should().Be(1, "so ha 1 unidade em estoque");
        }
        finally
        {
            using var sc = sp.CreateScope();
            await sc.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureDeletedAsync();
        }
    }
}

public class GatewayConfiguradoTests
{
    [Fact]
    public async Task Sem_credenciais_e_sem_flag_de_dev_o_gateway_recusa_tudo_e_nunca_aprova()
    {
        using var sp = Infra.Container();
        var gw = sp.GetRequiredService<IPaymentGateway>();
        gw.Should().BeOfType<GatewayNaoConfigurado>();
        var req = new PagamentoRequest("R1", 10m, "d", "a@b.com", "Maria Souza", "52998224725", false, "tok_aprovado", 1, "visa", null, DateTimeOffset.UtcNow.AddMinutes(30), null);
        await FluentActions.Awaiting(() => gw.CriarPagamentoAsync(req)).Should().ThrowAsync<PagamentoException>();
    }

    [Fact]
    public void Flag_de_dev_habilita_o_fake_e_credencial_habilita_o_mercado_pago()
    {
        using var dev = Infra.Container(cfg: new() { ["Pagamentos:Fake"] = "true" });
        dev.GetRequiredService<IPaymentGateway>().Should().BeOfType<FakePaymentGateway>();
        using var prod = Infra.Container(cfg: new() { ["MercadoPago:AccessToken"] = "APP_USR-x" });
        prod.GetRequiredService<IPaymentGateway>().Should().BeOfType<MercadoPagoGateway>();
    }
}
