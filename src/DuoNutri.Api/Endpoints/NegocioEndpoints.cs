using Hangfire;
using Microsoft.EntityFrameworkCore;
using DuoNutri.Core;
using DuoNutri.Infra.Data;
using DuoNutri.Infra.Importacoes;
using DuoNutri.Infra.Services;
using DuoNutri.Infra.Sync;

namespace DuoNutri.Api.Endpoints;

public record MovimentacaoRequest(int ProdutoId, TipoMovimentacao Tipo, decimal Quantidade, decimal? CustoUnitario,
    string? Observacao, bool AtualizarCusto, bool GerarLancamento = true);
public record MinimoRequest(int Minimo);
public record CustoRequest(decimal? Custo);
public record TaxasRequest(decimal ComissaoPct, decimal TaxaFixa, decimal ImpostoPct, bool TaxaFixaPorItem = false);
public record EmbalagemRequest(DateOnly Data, int? CanalId, decimal Valor, string? Observacao);
public record LancamentoRequest(DateOnly Data, int CategoriaId, string Descricao, string? Contraparte, decimal Valor,
    StatusLancamento Status, string? Observacao);

public static class NegocioEndpoints
{
    // Erros de validacao dos servicos viram 400 com mensagem em portugues.
    private static async Task<IResult> Seguro(Func<Task<IResult>> f)
    {
        try { return await f(); }
        catch (ArgumentException ex) { return Results.BadRequest(new { erro = ex.Message }); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { erro = ex.Message }); }
    }

    public static void MapEstoque(this WebApplication app)
    {
        app.MapGet("/estoque", async (bool? abaixoMinimo, string? busca, EstoqueService s, CancellationToken ct) =>
            Results.Ok(await s.ListarAsync(abaixoMinimo ?? false, busca, ct)));

        app.MapGet("/produtos/busca", async (string? q, EstoqueService s, CancellationToken ct) =>
            Results.Ok(await s.BuscarProdutosAsync(q, ct)));

        app.MapPut("/produtos/{id:int}/estoque-minimo", (int id, MinimoRequest r, EstoqueService s, CancellationToken ct) =>
            Seguro(async () => await s.DefinirEstoqueMinimoAsync(id, r.Minimo, ct) ? Results.NoContent() : Results.NotFound()));

        app.MapPut("/produtos/{id:int}/custo", (int id, CustoRequest r, EstoqueService s, CancellationToken ct) =>
            Seguro(async () => await s.DefinirCustoAsync(id, r.Custo, ct) ? Results.NoContent() : Results.NotFound()));

        app.MapGet("/movimentacoes", async (int? pagina, int? tamanho, MovimentacaoService s, CancellationToken ct) =>
            Results.Ok(await s.ListarAsync(pagina ?? 1, tamanho ?? 50, ct)));

        app.MapGet("/movimentacoes/modo", (MovimentacaoService s) => Results.Ok(new { somenteLeitura = s.ReadOnly }));

        app.MapPost("/movimentacoes", (MovimentacaoRequest r, MovimentacaoService s, IBackgroundJobClient jobs, HttpContext ctx, CancellationToken ct) =>
            Seguro(async () =>
            {
                var m = await s.CriarAsync(new NovaMovimentacao(r.ProdutoId, r.Tipo, r.Quantidade, r.CustoUnitario,
                    r.Observacao, r.AtualizarCusto, r.GerarLancamento), ctx.User.Usuario(), ct);
                // Somente leitura: salva, mas nao enfileira o envio ao Bling.
                if (!s.ReadOnly) jobs.Enqueue<SyncJobs>(j => j.EnviarMovimentacao(m.Id, default));
                return Results.Created($"/movimentacoes/{m.Id}", new { m.Id, status = m.BlingSyncStatus, somenteLeitura = s.ReadOnly });
            }));

        app.MapPost("/movimentacoes/{id:int}/reenviar", async (int id, AppDbContext db, MovimentacaoService s, IBackgroundJobClient jobs) =>
        {
            var m = await db.Movimentacoes.FindAsync(id);
            if (m is null) return Results.NotFound();
            if (s.ReadOnly) return Results.Conflict(new { erro = "Modo somente leitura: nada e enviado ao Bling." });
            if (m.BlingSyncStatus == SyncStatus.Ok) return Results.Conflict(new { erro = "Movimentacao ja enviada." });
            jobs.Enqueue<SyncJobs>(j => j.EnviarMovimentacao(id, default));
            return Results.Accepted();
        });

        app.MapPost("/vendas-diretas", (NovaVendaDireta v, VendaDiretaService s, MovimentacaoService mov, IBackgroundJobClient jobs,
            HttpContext ctx, CancellationToken ct) => Seguro(async () =>
        {
            var r = await s.CriarAsync(v, ctx.User.Usuario(), ct);
            if (!mov.ReadOnly) foreach (var id in r.MovimentacaoIds) jobs.Enqueue<SyncJobs>(j => j.EnviarMovimentacao(id, default));
            return Results.Created($"/pedidos/{r.PedidoId}", r);
        }));

        app.MapPost("/vendas-diretas/{id:int}/cancelar", (int id, VendaDiretaService s, MovimentacaoService mov, IBackgroundJobClient jobs,
            HttpContext ctx, CancellationToken ct) => Seguro(async () =>
        {
            var movs = await s.CancelarAsync(id, ctx.User.Usuario(), ct);
            if (!mov.ReadOnly) foreach (var m in movs) jobs.Enqueue<SyncJobs>(j => j.EnviarMovimentacao(m, default));
            return Results.NoContent();
        }));
    }

    public static void MapDashboard(this WebApplication app)
    {
        app.MapGet("/dashboard/resumo", async (DateOnly? de, DateOnly? ate, DashboardService s, CancellationToken ct) =>
            Results.Ok(await s.ResumoAsync(de, ate, ct)));

        app.MapGet("/dashboard/serie", async (DateOnly? de, DateOnly? ate, string? agrupamento, DashboardService s, CancellationToken ct) =>
            Results.Ok(await s.SerieAsync(de, ate, agrupamento ?? "dia", ct)));

        app.MapGet("/dashboard/top-produtos", async (DateOnly? de, DateOnly? ate, int? limite, DashboardService s, CancellationToken ct) =>
            Results.Ok(await s.TopProdutosAsync(de, ate, limite ?? 10, ct)));

        app.MapGet("/dashboard/margem", async (DateOnly? de, DateOnly? ate, string? agrupamento, MargemService m,
            TimeProvider clock, CancellationToken ct) =>
        {
            var p = Periodo.Normalizar(de, ate, clock);
            return Results.Ok(string.Equals(agrupamento, "produto", StringComparison.OrdinalIgnoreCase)
                ? await m.PorProdutoAsync(p, ct) : await m.PorCanalAsync(p, ct));
        });

        app.MapGet("/pedidos", async (DateOnly? de, DateOnly? ate, int? canal, string? situacao, int? pagina, int? tamanho,
            DashboardService s, CancellationToken ct) =>
            Results.Ok(await s.PedidosAsync(de, ate, canal, situacao, pagina ?? 1, tamanho ?? 50, ct)));

        app.MapGet("/pedidos/situacoes", async (DashboardService s, CancellationToken ct) => Results.Ok(await s.SituacoesAsync(ct)));

        app.MapGet("/canais", async (AppDbContext db, CancellationToken ct) =>
            Results.Ok(await db.Canais.AsNoTracking().OrderBy(c => c.Nome)
                .Select(c => new
                {
                    c.Id, c.Nome, c.Tipo, importavel = c.Nome == "Mercado Livre" || c.Nome == "TikTok",
                    taxas = db.CanalTaxas.Where(t => t.CanalId == c.Id)
                        .Select(t => new { t.ComissaoPct, t.TaxaFixa, t.ImpostoPct, t.TaxaFixaPorItem }).FirstOrDefault(),
                }).ToListAsync(ct)));

        app.MapGet("/financeiro/dre", async (DateOnly? de, DateOnly? ate, DreService s, TimeProvider clock, CancellationToken ct) =>
            Results.Ok(await s.GerarAsync(Periodo.Normalizar(de, ate, clock), ct)));
        app.MapPost("/financeiro/recalcular-estimados", async (FinanceiroService s, CancellationToken ct) =>
            Results.Ok(new { atualizados = await s.RecalcularEstimadosAsync(ct) }));

        app.MapPut("/canais/{id:int}/taxas", async (int id, TaxasRequest r, AppDbContext db, CancellationToken ct) =>
        {
            if (r.ComissaoPct is < 0 or > 100 || r.ImpostoPct is < 0 or > 100 || r.TaxaFixa < 0)
                return Results.BadRequest(new { erro = "Percentuais devem estar entre 0 e 100." });
            if (!await db.Canais.AnyAsync(c => c.Id == id, ct)) return Results.NotFound();
            var t = await db.CanalTaxas.FindAsync([id], ct);
            if (t is null) { t = new CanalTaxas { CanalId = id }; db.CanalTaxas.Add(t); }
            t.ComissaoPct = r.ComissaoPct; t.TaxaFixa = r.TaxaFixa; t.ImpostoPct = r.ImpostoPct; t.TaxaFixaPorItem = r.TaxaFixaPorItem;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        app.MapGet("/embalagem", async (DateOnly? de, DateOnly? ate, AppDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var p = Periodo.Normalizar(de, ate, clock);
            return Results.Ok(await db.EmbalagemCustos.AsNoTracking().Where(e => e.Data >= p.De && e.Data <= p.Ate)
                .OrderByDescending(e => e.Data).ToListAsync(ct));
        });

        app.MapPost("/embalagem", async (EmbalagemRequest r, AppDbContext db, CancellationToken ct) =>
        {
            if (r.Valor <= 0) return Results.BadRequest(new { erro = "Valor deve ser maior que zero." });
            var e = new EmbalagemCusto { Data = r.Data, CanalId = r.CanalId, Valor = r.Valor, Observacao = r.Observacao };
            db.EmbalagemCustos.Add(e);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/embalagem/{e.Id}", e);
        });

        app.MapDelete("/embalagem/{id:int}", async (int id, AppDbContext db, CancellationToken ct) =>
        {
            var e = await db.EmbalagemCustos.FindAsync([id], ct);
            if (e is null) return Results.NotFound();
            db.EmbalagemCustos.Remove(e);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }

    public static void MapFinanceiro(this WebApplication app)
    {
        app.MapGet("/financeiro/categorias", async (FinanceiroService s, CancellationToken ct) => Results.Ok(await s.CategoriasAsync(ct)));

        app.MapGet("/financeiro/resumo", async (DateOnly? de, DateOnly? ate, FinanceiroService s, CancellationToken ct) =>
            Results.Ok(await s.ResumoAsync(de, ate, ct)));

        app.MapGet("/financeiro/fluxo-mensal", async (int? ano, FinanceiroService s, TimeProvider clock, CancellationToken ct) =>
            Results.Ok(await s.FluxoMensalAsync(ano ?? DuoNutri.Infra.Fuso.Hoje(clock.GetUtcNow()).Year, ct)));

        app.MapGet("/financeiro/categorias-totais", async (DateOnly? de, DateOnly? ate, FinanceiroService s, CancellationToken ct) =>
            Results.Ok((await s.ResumoAsync(de, ate, ct)).Categorias));

        app.MapGet("/financeiro/lancamentos", async (DateOnly? de, DateOnly? ate, TipoLancamento? tipo, int? categoria, int? pagina,
            int? tamanho, FinanceiroService s, CancellationToken ct) =>
            Results.Ok(await s.ListarAsync(de, ate, tipo, categoria, pagina ?? 1, tamanho ?? 100, ct)));

        app.MapPost("/financeiro/lancamentos", (LancamentoRequest r, FinanceiroService s, CancellationToken ct) => Seguro(async () =>
        {
            var l = await s.CriarAsync(new NovoLancamento(r.Data, r.CategoriaId, r.Descricao, r.Contraparte, r.Valor, r.Status, r.Observacao), ct);
            return Results.Created($"/financeiro/lancamentos/{l.Id}", new { l.Id });
        }));

        app.MapPut("/financeiro/lancamentos/{id:int}", (int id, LancamentoRequest r, FinanceiroService s, CancellationToken ct) => Seguro(async () =>
        {
            var l = await s.AtualizarAsync(id, new NovoLancamento(r.Data, r.CategoriaId, r.Descricao, r.Contraparte, r.Valor, r.Status, r.Observacao), ct);
            return l is null ? Results.NotFound() : Results.NoContent();
        }));

        app.MapDelete("/financeiro/lancamentos/{id:int}", (int id, FinanceiroService s, CancellationToken ct) =>
            Seguro(async () => await s.ExcluirAsync(id, ct) ? Results.NoContent() : Results.NotFound()));

        app.MapGet("/financeiro/exportar", async (DateOnly? de, DateOnly? ate, FinanceiroService s, CancellationToken ct) =>
        {
            var bytes = await s.ExportarXlsxAsync(de, ate, ct);
            return Results.File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"duonutri-financeiro-{DateTime.Now:yyyyMMdd}.xlsx");
        });
    }

    public static void MapImportacoes(this WebApplication app)
    {
        app.MapGet("/importacoes", async (ImportacaoService s, CancellationToken ct) => Results.Ok(await s.ListarAsync(ct)));

        // confirmar=false (padrao): so devolve a pre-visualizacao. confirmar=true grava.
        app.MapPost("/importacoes/{canalId:int}", async (int canalId, bool? confirmar, IFormFile arquivo, ImportacaoService s,
            HttpContext ctx, CancellationToken ct) =>
        {
            if (arquivo.Length is 0 or > 20_000_000) return Results.BadRequest(new { erro = "Arquivo vazio ou maior que 20 MB." });
            using var ms = new MemoryStream();
            await arquivo.CopyToAsync(ms, ct);
            try
            {
                if (confirmar == true)
                    return Results.Ok(await s.ConfirmarAsync(canalId, ms.ToArray(), arquivo.FileName, ctx.User.Usuario(), ct));
                return Results.Ok(await s.PreviaAsync(canalId, ms.ToArray(), arquivo.FileName, ct));
            }
            catch (RelatorioInvalidoException ex) { return Results.BadRequest(new { erro = ex.Message }); }
            catch (ArgumentException ex) { return Results.BadRequest(new { erro = ex.Message }); }
            catch (InvalidOperationException ex) { return Results.Conflict(new { erro = ex.Message }); }
        }).DisableAntiforgery();
    }
}
