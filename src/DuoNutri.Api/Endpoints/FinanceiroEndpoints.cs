using Microsoft.EntityFrameworkCore;
using DuoNutri.Core;
using DuoNutri.Infra.Data;
using DuoNutri.Infra.Importacoes;
using DuoNutri.Infra.Services;
using static DuoNutri.Api.Endpoints.Resultados;

namespace DuoNutri.Api.Endpoints;

public record LancamentoRequest(DateOnly Data, int CategoriaId, string Descricao, string? Contraparte, decimal Valor,
    StatusLancamento Status, string? Observacao);

// Modulo Financeiro: caixa (lancamentos), resultado por competencia (DRE), margem e os custos que nao vem
// de pedido. Caixa e resultado nao se somam (ver CLAUDE.md, regra 7).
public static class FinanceiroEndpoints
{
    public static void MapFinanceiro(this WebApplication app)
    {
        var g = app.MapGroup("/admin/financeiro");

        // --- Caixa (lancamentos) ---
        g.MapGet("/categorias", async (FinanceiroService s, CancellationToken ct) => Results.Ok(await s.CategoriasAsync(ct)));

        g.MapGet("/resumo", async (DateOnly? de, DateOnly? ate, FinanceiroService s, CancellationToken ct) =>
            Results.Ok(await s.ResumoAsync(de, ate, ct)));

        g.MapGet("/fluxo-mensal", async (int? ano, FinanceiroService s, TimeProvider clock, CancellationToken ct) =>
            Results.Ok(await s.FluxoMensalAsync(ano ?? DuoNutri.Infra.Fuso.Hoje(clock.GetUtcNow()).Year, ct)));

        g.MapGet("/categorias-totais", async (DateOnly? de, DateOnly? ate, FinanceiroService s, CancellationToken ct) =>
            Results.Ok((await s.ResumoAsync(de, ate, ct)).Categorias));

        g.MapGet("/lancamentos", async (DateOnly? de, DateOnly? ate, TipoLancamento? tipo, int? categoria, int? pagina,
            int? tamanho, FinanceiroService s, CancellationToken ct) =>
            Results.Ok(await s.ListarAsync(de, ate, tipo, categoria, pagina ?? 1, tamanho ?? 100, ct)));

        g.MapPost("/lancamentos", (LancamentoRequest r, FinanceiroService s, CancellationToken ct) => Seguro(async () =>
        {
            var l = await s.CriarAsync(new NovoLancamento(r.Data, r.CategoriaId, r.Descricao, r.Contraparte, r.Valor, r.Status, r.Observacao), ct);
            return Results.Created($"/admin/financeiro/lancamentos/{l.Id}", new { l.Id });
        }));

        g.MapPut("/lancamentos/{id:int}", (int id, LancamentoRequest r, FinanceiroService s, CancellationToken ct) => Seguro(async () =>
        {
            var l = await s.AtualizarAsync(id, new NovoLancamento(r.Data, r.CategoriaId, r.Descricao, r.Contraparte, r.Valor, r.Status, r.Observacao), ct);
            return l is null ? Results.NotFound() : Results.NoContent();
        }));

        g.MapDelete("/lancamentos/{id:int}", (int id, FinanceiroService s, CancellationToken ct) =>
            Seguro(async () => await s.ExcluirAsync(id, ct) ? Results.NoContent() : Results.NotFound()));

        g.MapGet("/exportar", async (DateOnly? de, DateOnly? ate, FinanceiroService s, CancellationToken ct) =>
        {
            var bytes = await s.ExportarXlsxAsync(de, ate, ct);
            return Results.File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"duonutri-financeiro-{DateTime.Now:yyyyMMdd}.xlsx");
        });

        // --- Resultado e margem ---
        g.MapGet("/dre", async (DateOnly? de, DateOnly? ate, DreService s, TimeProvider clock, CancellationToken ct) =>
            Results.Ok(await s.GerarAsync(Periodo.Normalizar(de, ate, clock), ct)));

        g.MapGet("/margem", async (DateOnly? de, DateOnly? ate, string? agrupamento, MargemService m,
            TimeProvider clock, CancellationToken ct) =>
        {
            var p = Periodo.Normalizar(de, ate, clock);
            return Results.Ok(agrupamento?.ToLowerInvariant() switch
            {
                "produto" => await m.PorProdutoAsync(p, ct),
                "pedido" => await m.PorPedidoAsync(p, ct),
                _ => await m.PorCanalAsync(p, ct),
            });
        });

        g.MapPost("/recalcular-estimados", async (FinanceiroService s, CancellationToken ct) =>
            Results.Ok(new { atualizados = await s.RecalcularEstimadosAsync(ct) }));

        // --- Embalagem: estoque proprio. A compra entra pelo caixa; so o uso vira custo do dia. ---
        g.MapGet("/embalagem/estoque", async (EmbalagemService s, CancellationToken ct) =>
            Results.Ok(await s.EstoqueAsync(ct)));

        g.MapGet("/embalagem/lancamentos", async (EmbalagemService s, CancellationToken ct) =>
            Results.Ok(await s.LancamentosDisponiveisAsync(ct)));

        g.MapPost("/embalagem/compras", (NovaCompra n, EmbalagemService s, HttpContext ctx, CancellationToken ct) => Seguro(async () =>
        {
            var c = await s.RegistrarCompraAsync(n, ctx.User.Usuario(), ct);
            return Results.Created($"/admin/financeiro/embalagem/compras/{c.Id}", new { c.Id });
        }));

        g.MapGet("/embalagem/pedidos", async (DateOnly data, EmbalagemService s, CancellationToken ct) =>
            Results.Ok(await s.PedidosDoDiaAsync(data, ct)));

        g.MapGet("/embalagem/usos", async (DateOnly? de, DateOnly? ate, EmbalagemService s, CancellationToken ct) =>
            Results.Ok(await s.UsosAsync(de, ate, ct)));

        g.MapPost("/embalagem/usos", (NovoUso n, EmbalagemService s, HttpContext ctx, CancellationToken ct) => Seguro(async () =>
        {
            var u = await s.RegistrarUsoAsync(n, ctx.User.Usuario(), ct);
            return Results.Created($"/admin/financeiro/embalagem/usos/{u.Id}", new { u.Id });
        }));

        g.MapDelete("/embalagem/usos/{id:int}", (int id, EmbalagemService s, CancellationToken ct) =>
            Seguro(async () => await s.ExcluirUsoAsync(id, ct) ? Results.NoContent() : Results.NotFound()));

        // --- Relatorios do marketplace (trazem a taxa real de cada pedido) ---
        g.MapGet("/importacoes", async (ImportacaoService s, CancellationToken ct) => Results.Ok(await s.ListarAsync(ct)));

        // confirmar=false (padrao): so devolve a pre-visualizacao. confirmar=true grava.
        g.MapPost("/importacoes/{canalId:int}", async (int canalId, bool? confirmar, IFormFile arquivo, ImportacaoService s,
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
