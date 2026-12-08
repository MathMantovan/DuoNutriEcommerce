using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using DuoNutri.Core;
using DuoNutri.Infra.Data;

namespace DuoNutri.Infra.Services;

public record NovoLancamento(DateOnly Data, int CategoriaId, string Descricao, string? Contraparte, decimal Valor,
    StatusLancamento Status, string? Observacao);

public record LancamentoLista(int Id, DateOnly Data, int CategoriaId, string Categoria, TipoLancamento Tipo, string Descricao,
    string? Contraparte, decimal Valor, StatusLancamento Status, string? Observacao, OrigemLancamento Origem, int? PedidoId,
    /// <summary>Ja virou estoque de embalagem: nao se altera nem se exclui (ver <see cref="EmbalagemService"/>).</summary>
    bool EmEmbalagem);

public record CategoriaTotal(int CategoriaId, string Categoria, TipoLancamento Tipo, decimal Total, decimal PctDoTotal);

public record ResumoFinanceiro(DateOnly De, DateOnly Ate, decimal Receitas, decimal Despesas, decimal Saldo,
    decimal? MargemPct, decimal TicketMedio, decimal PendenteReceber, decimal PendentePagar,
    List<CategoriaTotal> Categorias);

public record MesFluxo(int Mes, decimal Entradas, decimal Saidas, decimal Resultado, decimal? MargemPct, int Operacoes);

public class FinanceiroService(AppDbContext db, TimeProvider clock)
{
    // Categorias da planilha da cliente (+ Amazon e Shopee, que ela tambem vende).
    public static readonly (string Nome, TipoLancamento Tipo)[] CategoriasPadrao =
    [
        ("Venda Direta / WhatsApp", TipoLancamento.Entrada), ("TikTok", TipoLancamento.Entrada),
        ("Loja Própria", TipoLancamento.Entrada), ("Mercado Livre", TipoLancamento.Entrada), ("Amazon", TipoLancamento.Entrada), ("Shopee", TipoLancamento.Entrada),
        ("Reembolso / Estorno", TipoLancamento.Entrada), ("Aporte de Sócio", TipoLancamento.Entrada),
        ("Outras Entradas", TipoLancamento.Entrada),
        ("Compra de Mercadorias / Estoque", TipoLancamento.Saida), ("Embalagens e Papelaria", TipoLancamento.Saida),
        ("Fretes e Entregas", TipoLancamento.Saida), ("Taxas e Comissões", TipoLancamento.Saida),
        ("Marketing e Tráfego", TipoLancamento.Saida), ("Impostos / MEI", TipoLancamento.Saida),
        ("Despesas Fixas / Administrativas", TipoLancamento.Saida), ("Pró-labore / Retiradas", TipoLancamento.Saida),
        ("Outras Despesas", TipoLancamento.Saida),
    ];

    public async Task GarantirCategoriasAsync(CancellationToken ct = default)
    {
        var existentes = await db.Categorias.Select(c => new { c.Nome, c.Tipo }).ToListAsync(ct);
        foreach (var (nome, tipo) in CategoriasPadrao)
            if (!existentes.Any(e => e.Nome == nome && e.Tipo == tipo))
                db.Categorias.Add(new Categoria { Nome = nome, Tipo = tipo });
        await db.SaveChangesAsync(ct);
    }

    public Task<List<Categoria>> CategoriasAsync(CancellationToken ct = default) =>
        db.Categorias.AsNoTracking().Where(c => c.Ativa).OrderBy(c => c.Tipo).ThenBy(c => c.Nome).ToListAsync(ct);

    // ---------------- Lancamentos manuais ----------------

    public async Task<Lancamento> CriarAsync(NovoLancamento n, CancellationToken ct = default)
    {
        var l = new Lancamento { Origem = OrigemLancamento.Manual };
        await Aplicar(l, n, ct);
        db.Lancamentos.Add(l);
        await db.SaveChangesAsync(ct);
        return l;
    }

    public async Task<Lancamento?> AtualizarAsync(int id, NovoLancamento n, CancellationToken ct = default)
    {
        var l = await db.Lancamentos.FindAsync([id], ct);
        if (l is null) return null;
        await GarantirNaoEmbalagemAsync(id, "alterado", ct);
        if (l.Origem != OrigemLancamento.Manual) throw new InvalidOperationException("Lancamentos automaticos nao podem ser editados.");
        await Aplicar(l, n, ct);
        await db.SaveChangesAsync(ct);
        return l;
    }

    /// <summary>
    /// Lancamento ja repartido em embalagens vira a origem daquele estoque: mexer nele deixaria o inventario
    /// sem lastro, ou com lastro de valor diferente. O banco ja barra a exclusao pela FK; aqui a recusa vem
    /// com mensagem em vez de estourar DbUpdateException.
    /// </summary>
    private async Task GarantirNaoEmbalagemAsync(int lancamentoId, string verbo, CancellationToken ct)
    {
        if (await db.EmbalagemCompras.AnyAsync(c => c.LancamentoId == lancamentoId, ct))
            throw new InvalidOperationException(
                $"Este lancamento ja foi repartido em estoque de embalagens e nao pode ser {verbo}. " +
                "Para mexer nele seria preciso desfazer antes a compra em Financeiro > Embalagem.");
    }

    public async Task<bool> ExcluirAsync(int id, CancellationToken ct = default)
    {
        var l = await db.Lancamentos.FindAsync([id], ct);
        if (l is null) return false;
        await GarantirNaoEmbalagemAsync(id, "excluido", ct);
        if (l.Origem != OrigemLancamento.Manual) throw new InvalidOperationException("Lancamentos automaticos nao podem ser excluidos.");
        db.Lancamentos.Remove(l);
        await db.SaveChangesAsync(ct);
        return true;
    }

    private async Task Aplicar(Lancamento l, NovoLancamento n, CancellationToken ct)
    {
        if (n.Valor <= 0) throw new ArgumentException("Valor deve ser maior que zero.");
        if (string.IsNullOrWhiteSpace(n.Descricao)) throw new ArgumentException("Descricao obrigatoria.");
        var cat = await db.Categorias.FindAsync([n.CategoriaId], ct) ?? throw new ArgumentException("Categoria invalida.");
        l.Data = n.Data; l.CategoriaId = cat.Id; l.Tipo = cat.Tipo; l.Descricao = n.Descricao.Trim();
        l.Contraparte = n.Contraparte; l.Valor = n.Valor; l.Status = n.Status; l.Observacao = n.Observacao;
    }

    public async Task<Pagina<LancamentoLista>> ListarAsync(DateOnly? de, DateOnly? ate, TipoLancamento? tipo, int? categoriaId,
        int pagina, int tamanho, CancellationToken ct = default)
    {
        var per = Periodo.Normalizar(de, ate, clock);
        var q = db.Lancamentos.AsNoTracking().Where(l => l.Data >= per.De && l.Data <= per.Ate);
        if (tipo is { } t) q = q.Where(l => l.Tipo == t);
        if (categoriaId is { } c) q = q.Where(l => l.CategoriaId == c);
        pagina = Math.Max(1, pagina); tamanho = Math.Clamp(tamanho, 1, 500);
        var total = await q.CountAsync(ct);
        var itens = await q.OrderByDescending(l => l.Data).ThenByDescending(l => l.Id)
            .Skip((pagina - 1) * tamanho).Take(tamanho)
            .Select(l => new LancamentoLista(l.Id, l.Data, l.CategoriaId, l.Categoria!.Nome, l.Tipo, l.Descricao,
                l.Contraparte, l.Valor, l.Status, l.Observacao, l.Origem, l.PedidoId,
                db.EmbalagemCompras.Any(c => c.LancamentoId == l.Id)))
            .ToListAsync(ct);
        return new Pagina<LancamentoLista>(total, pagina, tamanho, itens);
    }

    /// <summary>
    /// Refaz as taxas estimadas (so as de origem "Estimado") com os percentuais atuais de canal_taxas.
    /// Dados reais (Bling, relatorio, gateway) nunca sao tocados.
    /// </summary>
    public async Task<int> RecalcularEstimadosAsync(CancellationToken ct = default)
    {
        var taxas = await db.CanalTaxas.ToDictionaryAsync(t => t.CanalId, ct);
        var pedidos = await db.Pedidos.Include(p => p.Itens).Include(p => p.Financeiro)
            .Where(p => p.Origem == OrigemPedido.Bling && p.CanalId != null && p.Financeiro != null && p.Financeiro.Origem == OrigemFinanceiro.Estimado)
            .ToListAsync(ct);
        var n = 0;
        foreach (var p in pedidos)
        {
            taxas.TryGetValue(p.CanalId!.Value, out var t);
            var (com, imp) = MargemCalculator.Estimar(p.TotalProdutos, t, p.Itens.Sum(i => i.Quantidade));
            if (p.Financeiro!.Comissao == com && p.Financeiro.Impostos == imp) continue;
            p.Financeiro.Comissao = com; p.Financeiro.Impostos = imp; n++;
        }
        await db.SaveChangesAsync(ct);
        if (n > 0) await SincronizarLancamentosDePedidosAsync(null, ct);
        return n;
    }

    // ---------------- Lancamentos automaticos de vendas ----------------

    /// <summary>
    /// Para cada pedido de marketplace (origem Bling) gera/atualiza uma entrada (receita) e, havendo taxas,
    /// uma saida "Taxas e Comissoes". Idempotente: chave (pedido, tipo). Vendas diretas ja nascem com o proprio lancamento.
    /// </summary>
    public async Task<int> SincronizarLancamentosDePedidosAsync(DateOnly? desde = null, CancellationToken ct = default)
    {
        await GarantirCategoriasAsync(ct);
        var cats = await db.Categorias.ToListAsync(ct);
        var catTaxas = cats.First(c => c.Nome == "Taxas e Comissões" && c.Tipo == TipoLancamento.Saida);
        var catOutras = cats.First(c => c.Nome == "Outras Entradas" && c.Tipo == TipoLancamento.Entrada);

        var q = db.Pedidos.Include(p => p.Canal).Include(p => p.Financeiro).Where(p => p.Origem != OrigemPedido.Local);
        if (desde is { } d) { var ini = Fuso.InicioDoDia(d); q = q.Where(p => p.Data >= ini); }
        var pedidos = await q.ToListAsync(ct);
        var ids = pedidos.Select(p => p.Id).ToList();
        var existentes = (await db.Lancamentos.Where(l => l.PedidoId != null && l.Origem == OrigemLancamento.Pedido).ToListAsync(ct))
            .Where(l => ids.Contains(l.PedidoId!.Value))
            .ToDictionary(l => (l.PedidoId!.Value, l.Tipo));

        var mudancas = 0;
        foreach (var p in pedidos)
        {
            var cancelado = Situacoes.EhCancelado(p.Situacao);
            var status = cancelado ? StatusLancamento.Cancelado : StatusLancamento.Pago;
            var dia = Fuso.DiaDe(p.Data);
            var cat = cats.FirstOrDefault(c => c.Tipo == TipoLancamento.Entrada && p.Canal != null && c.Nome == p.Canal.Nome) ?? catOutras;
            var f = p.Financeiro;
            var taxas = f is null ? 0m : f.Comissao + f.TarifaEnvio + f.CustoEnvio + f.TaxaParcelamento + f.Impostos + f.Afiliados + f.Reembolso;
            var desc = $"Pedido {p.Numero ?? p.BlingId?.ToString()} - {p.Canal?.Nome ?? "sem canal"}";

            mudancas += Upsert(existentes, p.Id, TipoLancamento.Entrada, cat.Id, dia, desc, p.TotalProdutos - p.TotalDesconto, status, null);
            var obs = f?.Origem == OrigemFinanceiro.Estimado ? "Taxas estimadas" : null;
            mudancas += Upsert(existentes, p.Id, TipoLancamento.Saida, catTaxas.Id, dia, "Taxas " + desc, taxas, status, obs, removerSeZero: true);
        }
        await db.SaveChangesAsync(ct);
        return mudancas;
    }

    private int Upsert(Dictionary<(int, TipoLancamento), Lancamento> existentes, int pedidoId, TipoLancamento tipo, int categoriaId,
        DateOnly dia, string desc, decimal valor, StatusLancamento status, string? obs, bool removerSeZero = false)
    {
        existentes.TryGetValue((pedidoId, tipo), out var l);
        if (valor <= 0)
        {
            if (l is not null && removerSeZero) { db.Lancamentos.Remove(l); existentes.Remove((pedidoId, tipo)); return 1; }
            if (l is null) return 0;
        }
        if (l is null)
        {
            db.Lancamentos.Add(new Lancamento
            {
                Data = dia, CategoriaId = categoriaId, Tipo = tipo, Descricao = desc, Valor = valor, Status = status,
                PedidoId = pedidoId, Origem = OrigemLancamento.Pedido, Observacao = obs,
            });
            return 1;
        }
        if (l.Valor == valor && l.Status == status && l.Data == dia && l.Observacao == obs && l.CategoriaId == categoriaId) return 0;
        l.Valor = valor; l.Status = status; l.Data = dia; l.Observacao = obs; l.CategoriaId = categoriaId; l.Descricao = desc;
        return 1;
    }

    // ---------------- Relatorios ----------------

    public async Task<ResumoFinanceiro> ResumoAsync(DateOnly? de, DateOnly? ate, CancellationToken ct = default)
    {
        var per = Periodo.Normalizar(de, ate, clock);
        var ls = await db.Lancamentos.AsNoTracking()
            .Where(l => l.Data >= per.De && l.Data <= per.Ate && l.Status != StatusLancamento.Cancelado)
            .Select(l => new { l.CategoriaId, Cat = l.Categoria!.Nome, l.Tipo, l.Valor, l.Status }).ToListAsync(ct);

        var pagos = ls.Where(l => l.Status == StatusLancamento.Pago).ToList();
        var receitas = pagos.Where(l => l.Tipo == TipoLancamento.Entrada).Sum(l => l.Valor);
        var despesas = pagos.Where(l => l.Tipo == TipoLancamento.Saida).Sum(l => l.Valor);

        var categorias = pagos.GroupBy(l => (l.CategoriaId, l.Cat, l.Tipo)).Select(g =>
        {
            var total = g.Sum(x => x.Valor);
            var baseTotal = g.Key.Tipo == TipoLancamento.Entrada ? receitas : despesas;
            return new CategoriaTotal(g.Key.CategoriaId, g.Key.Cat, g.Key.Tipo, total,
                baseTotal > 0 ? Math.Round(total / baseTotal, 4) : 0m);
        }).OrderBy(c => c.Tipo).ThenByDescending(c => c.Total).ToList();

        var pedidos = await db.Pedidos.AsNoTracking().Validos().NoPeriodo(per)
            .Select(p => p.TotalProdutos - p.TotalDesconto).ToListAsync(ct);
        var ticket = pedidos.Count == 0 ? 0m : Math.Round(pedidos.Sum() / pedidos.Count, 2);

        return new ResumoFinanceiro(per.De, per.Ate, receitas, despesas, receitas - despesas,
            receitas > 0 ? Math.Round((receitas - despesas) / receitas, 4) : null, ticket,
            ls.Where(l => l.Status == StatusLancamento.Pendente && l.Tipo == TipoLancamento.Entrada).Sum(l => l.Valor),
            ls.Where(l => l.Status == StatusLancamento.Pendente && l.Tipo == TipoLancamento.Saida).Sum(l => l.Valor),
            categorias);
    }

    public async Task<List<MesFluxo>> FluxoMensalAsync(int ano, CancellationToken ct = default)
    {
        var ini = new DateOnly(ano, 1, 1); var fim = new DateOnly(ano, 12, 31);
        var ls = await db.Lancamentos.AsNoTracking()
            .Where(l => l.Data >= ini && l.Data <= fim && l.Status == StatusLancamento.Pago)
            .Select(l => new { l.Data, l.Tipo, l.Valor }).ToListAsync(ct);
        return Enumerable.Range(1, 12).Select(m =>
        {
            var doMes = ls.Where(l => l.Data.Month == m).ToList();
            var e = doMes.Where(l => l.Tipo == TipoLancamento.Entrada).Sum(l => l.Valor);
            var s = doMes.Where(l => l.Tipo == TipoLancamento.Saida).Sum(l => l.Valor);
            return new MesFluxo(m, e, s, e - s, e > 0 ? Math.Round((e - s) / e, 4) : null, doMes.Count);
        }).ToList();
    }

    public async Task<byte[]> ExportarXlsxAsync(DateOnly? de, DateOnly? ate, CancellationToken ct = default)
    {
        var per = Periodo.Normalizar(de, ate, clock);
        var resumo = await ResumoAsync(per.De, per.Ate, ct);
        var lancs = await ListarAsync(per.De, per.Ate, null, null, 1, 500, ct);
        var todos = lancs.Itens;
        for (var p = 2; todos.Count < lancs.Total; p++)
            todos.AddRange((await ListarAsync(per.De, per.Ate, null, null, p, 500, ct)).Itens);
        var fluxo = await FluxoMensalAsync(per.Ate.Year, ct);

        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("Resumo");
        ws.Cell(1, 1).Value = $"DuoNutri - Resumo financeiro {per.De:dd/MM/yyyy} a {per.Ate:dd/MM/yyyy}";
        ws.Cell(1, 1).Style.Font.Bold = true;
        var linhas = new (string, decimal?)[]
        {
            ("Receitas", resumo.Receitas), ("Despesas", resumo.Despesas), ("Saldo", resumo.Saldo),
            ("Margem", resumo.MargemPct), ("Ticket medio", resumo.TicketMedio),
        };
        for (var i = 0; i < linhas.Length; i++) { ws.Cell(3 + i, 1).Value = linhas[i].Item1; ws.Cell(3 + i, 2).Value = linhas[i].Item2; }
        ws.Cell(6, 2).Style.NumberFormat.Format = "0.0%";
        ws.Range(3, 2, 7, 2).Style.NumberFormat.Format = "R$ #,##0.00";
        ws.Cell(6, 2).Style.NumberFormat.Format = "0.0%";
        var r = 10;
        foreach (var h in new[] { "Categoria", "Tipo", "Total (R$)", "% do total" }) ws.Cell(r, Array.IndexOf(new[] { "Categoria", "Tipo", "Total (R$)", "% do total" }, h) + 1).Value = h;
        ws.Range(r, 1, r, 4).Style.Font.Bold = true;
        foreach (var c in resumo.Categorias)
        {
            r++;
            ws.Cell(r, 1).Value = c.Categoria; ws.Cell(r, 2).Value = c.Tipo.ToString();
            ws.Cell(r, 3).Value = c.Total; ws.Cell(r, 3).Style.NumberFormat.Format = "R$ #,##0.00";
            ws.Cell(r, 4).Value = c.PctDoTotal; ws.Cell(r, 4).Style.NumberFormat.Format = "0.0%";
        }
        r += 2;
        ws.Cell(r, 1).Value = $"Fluxo mensal {per.Ate.Year}"; ws.Cell(r, 1).Style.Font.Bold = true; r++;
        var cab = new[] { "Mes", "Entradas", "Saidas", "Resultado", "Margem", "Operacoes" };
        for (var i = 0; i < cab.Length; i++) ws.Cell(r, i + 1).Value = cab[i];
        ws.Range(r, 1, r, 6).Style.Font.Bold = true;
        foreach (var m in fluxo)
        {
            r++;
            ws.Cell(r, 1).Value = m.Mes; ws.Cell(r, 2).Value = m.Entradas; ws.Cell(r, 3).Value = m.Saidas;
            ws.Cell(r, 4).Value = m.Resultado; ws.Cell(r, 5).Value = m.MargemPct; ws.Cell(r, 6).Value = m.Operacoes;
            ws.Range(r, 2, r, 4).Style.NumberFormat.Format = "R$ #,##0.00";
            ws.Cell(r, 5).Style.NumberFormat.Format = "0.0%";
        }
        ws.Columns().AdjustToContents();

        var wl = wb.AddWorksheet("Lancamentos");
        var cabL = new[] { "Data", "Tipo", "Categoria", "Descricao", "Fornecedor/Cliente", "Valor (R$)", "Status", "Observacoes" };
        for (var i = 0; i < cabL.Length; i++) wl.Cell(1, i + 1).Value = cabL[i];
        wl.Row(1).Style.Font.Bold = true;
        for (var i = 0; i < todos.Count; i++)
        {
            var l = todos[i]; var row = i + 2;
            wl.Cell(row, 1).Value = l.Data.ToDateTime(TimeOnly.MinValue); wl.Cell(row, 1).Style.DateFormat.Format = "dd/MM/yyyy";
            wl.Cell(row, 2).Value = l.Tipo == TipoLancamento.Entrada ? "Entrada" : "Saída";
            wl.Cell(row, 3).Value = l.Categoria; wl.Cell(row, 4).Value = l.Descricao; wl.Cell(row, 5).Value = l.Contraparte;
            wl.Cell(row, 6).Value = l.Valor; wl.Cell(row, 6).Style.NumberFormat.Format = "R$ #,##0.00";
            wl.Cell(row, 7).Value = l.Status.ToString(); wl.Cell(row, 8).Value = l.Observacao;
        }
        wl.Columns().AdjustToContents();

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }
}
