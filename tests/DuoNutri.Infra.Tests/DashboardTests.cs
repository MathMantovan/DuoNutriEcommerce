using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using DuoNutri.Core;
using DuoNutri.Infra.Data;
using DuoNutri.Infra.Services;
using Testcontainers.PostgreSql;

namespace DuoNutri.Infra.Tests;

/// <summary>
/// Confere os numeros do painel contra o seed ficticio, calculando o esperado direto dos dados.
/// A mesma bateria roda em memoria (sempre) e em Postgres real via Testcontainers (quando ha Docker/Podman).
/// </summary>
public abstract class DashboardTestsBase
{
    protected static readonly DateTimeOffset Agora = new(2026, 11, 24, 15, 0, 0, TimeSpan.Zero);
    protected abstract Task<AppDbContext> NovoDbAsync();

    private async Task<(AppDbContext db, DashboardService dash, MargemService marg, EstoqueService est)> PrepararAsync()
    {
        var db = await NovoDbAsync();
        var clock = new RelogioFixo(Agora);
        var fin = new FinanceiroService(db, clock);
        await new DbSeeder(db, fin, clock).SeedFicticioAsync();
        var marg = new MargemService(db);
        return (db, new DashboardService(db, marg, clock), marg, new EstoqueService(db, clock));
    }

    [SkippableFact]
    public async Task Seed_popula_pedidos_nos_4_canais_e_e_idempotente()
    {
        var (db, _, _, _) = await PrepararAsync();
        var por = await db.Pedidos.GroupBy(p => p.Canal!.Nome).Select(g => new { g.Key, N = g.Count() }).ToListAsync();
        por.Select(x => x.Key).Should().Contain(["Amazon", "Mercado Livre", "TikTok", "Shopee", Canais.VendaDireta]);

        var antes = await db.Pedidos.CountAsync();
        await new DbSeeder(db, new FinanceiroService(db, new RelogioFixo(Agora)), new RelogioFixo(Agora)).SeedFicticioAsync();
        (await db.Pedidos.CountAsync()).Should().Be(antes);
    }

    [SkippableFact]
    public async Task Resumo_bate_com_a_soma_direta_e_exclui_cancelados()
    {
        var (db, dash, _, _) = await PrepararAsync();
        var de = new DateOnly(2026, 11, 1); var ate = new DateOnly(2026, 11, 24);
        var per = new Periodo(de, ate);

        var validos = (await db.Pedidos.Include(p => p.Itens).ToListAsync())
            .Where(p => p.Data >= per.Ini && p.Data < per.Fim && !Situacoes.EhCancelado(p.Situacao)).ToList();
        var cancelados = (await db.Pedidos.ToListAsync())
            .Count(p => p.Data >= per.Ini && p.Data < per.Fim && Situacoes.EhCancelado(p.Situacao));
        cancelados.Should().BeGreaterThan(0, "o seed inclui cancelados para provar que ficam fora");

        var r = await dash.ResumoAsync(de, ate);

        r.Atual.Pedidos.Should().Be(validos.Count);
        r.Atual.Faturamento.Should().Be(validos.Sum(p => p.TotalProdutos - p.TotalDesconto));
        r.Atual.Itens.Should().Be(validos.Sum(p => p.Itens.Sum(i => i.Quantidade)));
        r.Atual.TicketMedio.Should().Be(Math.Round(r.Atual.Faturamento / r.Atual.Pedidos, 2));
        r.Atual.PorCanal.Sum(c => c.Faturamento).Should().Be(r.Atual.Faturamento);
        r.Atual.PorCanal.Sum(c => c.Pedidos).Should().Be(r.Atual.Pedidos);
        r.Atual.PorCanal.Select(c => c.Canal).Should().Contain(["Amazon", "Mercado Livre", "TikTok", "Shopee"]);
    }

    [SkippableFact]
    public async Task Periodo_anterior_tem_mesmo_tamanho_e_nao_se_sobrepoe()
    {
        var (db, dash, _, _) = await PrepararAsync();
        var r = await dash.ResumoAsync(new DateOnly(2026, 11, 15), new DateOnly(2026, 11, 24));
        var ant = new Periodo(new DateOnly(2026, 11, 5), new DateOnly(2026, 11, 14));
        var esperado = (await db.Pedidos.ToListAsync())
            .Where(p => p.Data >= ant.Ini && p.Data < ant.Fim && !Situacoes.EhCancelado(p.Situacao)).ToList();
        r.Anterior.Pedidos.Should().Be(esperado.Count);
        r.Anterior.Faturamento.Should().Be(esperado.Sum(p => p.TotalProdutos - p.TotalDesconto));
    }

    [SkippableFact]
    public async Task Serie_soma_o_mesmo_total_do_resumo_por_dia_e_por_semana()
    {
        var (_, dash, _, _) = await PrepararAsync();
        var de = new DateOnly(2026, 10, 25); var ate = new DateOnly(2026, 11, 24);
        var total = (await dash.ResumoAsync(de, ate)).Atual.Faturamento;

        var dia = await dash.SerieAsync(de, ate, "dia");
        var semana = await dash.SerieAsync(de, ate, "semana");

        dia.Sum(p => p.Faturamento).Should().Be(total);
        semana.Sum(p => p.Faturamento).Should().Be(total);
        semana.Select(p => p.Periodo).Distinct().Count().Should().BeLessThan(dia.Select(p => p.Periodo).Distinct().Count());
        semana.Select(p => DateOnly.Parse(p.Periodo).DayOfWeek).Should().OnlyContain(d => d == DayOfWeek.Monday);
    }

    [SkippableFact]
    public async Task Top_produtos_vem_ordenado_por_receita_e_respeita_o_limite()
    {
        var (_, dash, _, _) = await PrepararAsync();
        var top = await dash.TopProdutosAsync(new DateOnly(2026, 10, 1), new DateOnly(2026, 11, 24), 5);
        top.Should().HaveCount(5);
        top.Select(t => t.Receita).Should().BeInDescendingOrder();
    }

    [SkippableFact]
    public async Task Pedidos_paginados_filtram_por_canal_e_situacao()
    {
        var (db, dash, _, _) = await PrepararAsync();
        var shopee = await db.Canais.SingleAsync(c => c.Nome == "Shopee");
        var de = new DateOnly(2026, 10, 1); var ate = new DateOnly(2026, 11, 24);

        var pag = await dash.PedidosAsync(de, ate, shopee.Id, null, 1, 10);
        pag.Itens.Should().HaveCount(10).And.OnlyContain(p => p.Canal == "Shopee");
        pag.Total.Should().BeGreaterThan(10);
        (await dash.PedidosAsync(de, ate, shopee.Id, null, 2, 10)).Itens.Select(i => i.Id)
            .Should().NotIntersectWith(pag.Itens.Select(i => i.Id));

        var canc = await dash.PedidosAsync(de, ate, null, "Cancelado", 1, 200);
        canc.Itens.Should().NotBeEmpty().And.OnlyContain(p => p.Situacao == "Cancelado");
    }

    [SkippableFact]
    public async Task Margem_por_canal_soma_a_margem_do_resumo_e_sinaliza_origem_estimada()
    {
        var (_, dash, marg, _) = await PrepararAsync();
        var de = new DateOnly(2026, 11, 1); var ate = new DateOnly(2026, 11, 24);
        var resumo = await dash.ResumoAsync(de, ate);
        var porCanal = await marg.PorCanalAsync(new Periodo(de, ate));

        porCanal.Sum(l => l.Margem).Should().Be(resumo.Atual.Margem);
        porCanal.Sum(l => l.Receita).Should().Be(resumo.Atual.Faturamento);
        porCanal.Single(l => l.Chave == Canais.VendaDireta).Origem.Should().Be("real");
        resumo.Atual.OrigemTaxas.Should().BeOneOf("misto", "estimado", "real");
        resumo.Atual.MargemPct.Should().BeLessThan(1m);

        var porProduto = await marg.PorProdutoAsync(new Periodo(de, ate));
        porProduto.Sum(l => l.Receita).Should().BeApproximately(resumo.Atual.Faturamento, 0.05m + resumo.Atual.Pedidos * 0.0m);
    }

    [SkippableFact]
    public async Task Margem_marca_incompleta_quando_produto_sem_custo()
    {
        var (_, _, marg, _) = await PrepararAsync();
        var porProduto = await marg.PorProdutoAsync(new Periodo(new DateOnly(2026, 8, 1), new DateOnly(2026, 11, 24)));
        porProduto.Single(l => l.Chave.Contains("Coenzima")).Incompleta.Should().BeTrue();
        porProduto.Single(l => l.Chave.Contains("Whey Protein Concentrado 900g Chocolate")).Incompleta.Should().BeFalse();
    }

    [SkippableFact]
    public async Task Estoque_marca_abaixo_do_minimo_e_calcula_cobertura()
    {
        var (_, _, _, est) = await PrepararAsync();
        var todos = await est.ListarAsync(false, null);
        var abaixo = await est.ListarAsync(true, null);

        abaixo.Select(l => l.Sku).Should().BeEquivalentTo("WHEY-900-BA", "CREA-150", "COLA-300", "GLUT-300", "COQ-60");
        todos.Should().HaveCount(12);
        var whey = todos.Single(l => l.Sku == "WHEY-900-CH");
        whey.Saldo.Should().Be(85m);
        if (whey.MediaDiaria30d > 0) whey.DiasCobertura.Should().Be(Math.Round(whey.Saldo / whey.MediaDiaria30d, 1));
        (await est.ListarAsync(false, "creatina")).Should().OnlyContain(l => l.Nome.Contains("Creatina"));
    }

    [SkippableFact]
    public async Task Editar_minimo_e_custo_persistem()
    {
        var (db, _, _, est) = await PrepararAsync();
        var p = await db.Produtos.FirstAsync();
        (await est.DefinirEstoqueMinimoAsync(p.Id, 99)).Should().BeTrue();
        (await est.DefinirCustoAsync(p.Id, 12.34m)).Should().BeTrue();
        var depois = await db.Produtos.AsNoTracking().SingleAsync(x => x.Id == p.Id);
        depois.EstoqueMinimo.Should().Be(99);
        depois.PrecoCusto.Should().Be(12.34m);
        (await est.DefinirEstoqueMinimoAsync(-1 + 0 * p.Id + 123456, 1)).Should().BeFalse();
        await ((Func<Task>)(() => est.DefinirEstoqueMinimoAsync(p.Id, -5))).Should().ThrowAsync<ArgumentException>();
    }

    [SkippableFact]
    public async Task Financeiro_do_seed_fecha_com_a_soma_dos_lancamentos()
    {
        var (db, _, _, _) = await PrepararAsync();
        var fin = new FinanceiroService(db, new RelogioFixo(Agora));
        var de = new DateOnly(2026, 8, 1); var ate = new DateOnly(2026, 11, 24);
        var r = await fin.ResumoAsync(de, ate);

        var pagos = (await db.Lancamentos.ToListAsync()).Where(l => l.Data >= de && l.Data <= ate && l.Status == StatusLancamento.Pago).ToList();
        r.Receitas.Should().Be(pagos.Where(l => l.Tipo == TipoLancamento.Entrada).Sum(l => l.Valor));
        r.Despesas.Should().Be(pagos.Where(l => l.Tipo == TipoLancamento.Saida).Sum(l => l.Valor));
        r.Saldo.Should().Be(r.Receitas - r.Despesas);
        r.Categorias.Where(c => c.Tipo == TipoLancamento.Entrada).Sum(c => c.PctDoTotal).Should().BeApproximately(1m, 0.01m);
        (await fin.ExportarXlsxAsync(de, ate)).Length.Should().BeGreaterThan(2000);
    }
}

public class DashboardEmMemoriaTests : DashboardTestsBase
{
    protected override Task<AppDbContext> NovoDbAsync() => Task.FromResult(Infra.NovoDb());
}

public static class Docker
{
    public const string VarConexao = "TEST_PG_CONNECTION";

    public static bool Disponivel
    {
        get
        {
            if (Environment.GetEnvironmentVariable(VarConexao) is { Length: > 0 }) return true;
            if (Environment.GetEnvironmentVariable("DOCKER_HOST") is { Length: > 0 }) return true;
            if (!OperatingSystem.IsWindows()) return File.Exists("/var/run/docker.sock") || File.Exists($"/run/user/{Environment.GetEnvironmentVariable("UID")}/podman/podman.sock");
            try { return Directory.GetFiles(@"\.\pipe\").Any(p => p.EndsWith("dockerDesktopLinuxEngine") || p.EndsWith("docker_engine") || p.EndsWith("podman-machine-default")); }
            catch { return false; }
        }
    }
}

/// <summary>Mesma bateria contra Postgres 16 real. Pulada quando nao ha runtime de containers.</summary>
public class DashboardPostgresTests : DashboardTestsBase, IAsyncLifetime
{
    private PostgreSqlContainer? _pg;

    public async Task InitializeAsync()
    {
        if (!Docker.Disponivel || Environment.GetEnvironmentVariable(Docker.VarConexao) is { Length: > 0 }) return;
        _pg = new PostgreSqlBuilder().WithImage("postgres:16-alpine").Build();
        await _pg.StartAsync();
    }

    public async Task DisposeAsync() { if (_pg is not null) await _pg.DisposeAsync(); }

    protected override async Task<AppDbContext> NovoDbAsync()
    {
        Skip.IfNot(Docker.Disponivel, "Runtime de containers indisponivel; teste de integracao com Postgres pulado.");
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(Environment.GetEnvironmentVariable(Docker.VarConexao) is { Length: > 0 } c ? c : _pg!.GetConnectionString()).Options);
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();
        return db;
    }
}
