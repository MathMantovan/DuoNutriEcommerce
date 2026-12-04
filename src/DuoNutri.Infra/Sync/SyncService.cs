using System.Diagnostics;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using DuoNutri.Core;
using DuoNutri.Infra.Bling;
using DuoNutri.Infra.Data;

namespace DuoNutri.Infra.Sync;

public record SyncResumo(string Recurso, int Inseridos, int Atualizados, TimeSpan Duracao)
{
    public override string ToString() =>
        $"{Recurso}: {Inseridos} inseridos, {Atualizados} atualizados em {Duracao.TotalSeconds:F1}s";
}

public static class Recursos
{
    public const string Canais = "canais";
    public const string Produtos = "produtos";
    public const string Pedidos = "pedidos";
    public const string Estoque = "estoque";
    public static readonly string[] Todos = [Canais, Produtos, Pedidos, Estoque];
}

/// <summary>Sincronizacao incremental Bling -> Postgres. Todo upsert e feito pelo bling_id (idempotente).</summary>
public class SyncService(AppDbContext db, IBlingClient bling, IOptions<BlingOptions> options,
    TimeProvider clock, ILogger<SyncService> log)
{
    private readonly BlingOptions _o = options.Value;

    public async Task<SyncResumo> SincronizarAsync(string recurso, CancellationToken ct = default) => recurso switch
    {
        Recursos.Canais => await SyncCanaisAsync(ct),
        Recursos.Produtos => await SyncProdutosAsync(ct),
        Recursos.Pedidos => await SyncPedidosAsync(ct),
        Recursos.Estoque => await SyncEstoqueAsync(ct),
        _ => throw new ArgumentException($"Recurso desconhecido: {recurso}"),
    };

    /// <summary>
    /// Vincula cada canal de venda do Bling ao canal pelo nome normalizado. Varios canais do Bling podem cair no mesmo
    /// canal (ex.: "TikTok" inativo e "TikTok Shop"); os pedidos de todos entram nele. Inseridos/atualizados contam lojas.
    /// </summary>
    public async Task<SyncResumo> SyncCanaisAsync(CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        int ins = 0, upd = 0;
        var canais = await db.Canais.Include(c => c.LojasBling).ToListAsync(ct);
        await foreach (var c in bling.ListarCanaisAsync(ct))
        {
            var nome = _o.LojaProprioId == c.Id ? Canais.Loja : Canais.Normalizar(c.Descricao);
            var destino = canais.FirstOrDefault(x => x.Nome == nome);
            if (destino is null)
            {
                destino = new Canal { Nome = nome, Tipo = c.Tipo ?? "" };
                db.Canais.Add(destino); canais.Add(destino);
            }

            var atual = canais.FirstOrDefault(x => x.LojasBling.Any(l => l.BlingLojaId == c.Id));
            var loja = atual?.LojasBling.First(l => l.BlingLojaId == c.Id);
            if (loja is null)
            {
                loja = new CanalLojaBling { BlingLojaId = c.Id };
                destino.LojasBling.Add(loja); ins++;
            }
            else
            {
                if (atual != destino) { atual!.LojasBling.Remove(loja); destino.LojasBling.Add(loja); }  // ex.: BLING_LOJA_PROPRIO_ID configurado depois
                upd++;
            }
            loja.Descricao = c.Descricao ?? "";
            loja.Ativa = c.Situacao is null or 1;
        }
        await db.SaveChangesAsync(ct);
        return await Concluir(Recursos.Canais, ins, upd, sw, clock.GetUtcNow(), ct);
    }

    public async Task<SyncResumo> SyncProdutosAsync(CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var inicio = clock.GetUtcNow();
        var estado = await Estado(Recursos.Produtos, ct);
        var desde = estado.CursorData?.UtcDateTime;
        int ins = 0, upd = 0;

        var porBling = (await db.Produtos.Where(p => p.BlingId != null).ToListAsync(ct))
            .ToDictionary(p => p.BlingId!.Value);
        var semPrecos = new List<(long BlingId, Produto Prod)>();
        await foreach (var p in bling.ListarProdutosAsync(desde, ct))
        {
            if (!porBling.TryGetValue(p.Id, out var prod))
            {
                // SKU criado no admin que ja existe no Bling: adota em vez de duplicar.
                prod = p.Codigo is { Length: > 0 } cod
                    ? await db.Produtos.FirstOrDefaultAsync(x => x.BlingId == null && x.Sku == cod, ct) : null;
                if (prod is null) { prod = new Produto(); db.Produtos.Add(prod); ins++; } else upd++;
                prod.BlingId = p.Id; prod.StatusBling = StatusBling.Ok; prod.BlingErro = null;
                porBling[p.Id] = prod;
            }
            else upd++;
            // EstoqueMinimo e do sistema: o sync nunca sobrescreve.
            // O custo e do Bling, como o saldo. A listagem /produtos nao traz "precos": quando faltar, o custo
            // vem do detalhe, logo abaixo. Nunca se apaga o que esta gravado so porque o objeto nao veio.
            if (p.Precos is not null) prod.PrecoCusto = p.Precos.Custo;
            else semPrecos.Add((p.Id, prod));
            prod.Sku = p.Codigo ?? prod.Sku;
            prod.Nome = p.Nome ?? prod.Nome;
            prod.Ativo = !string.Equals(p.Situacao, "I", StringComparison.OrdinalIgnoreCase);
            prod.AtualizadoEm = inicio;
        }

        // Uma requisicao por produto, limitada pelo rate limiter do cliente. Tranquilo em catalogo pequeno;
        // se o catalogo crescer muito, vale um job separado e menos frequente so para custo.
        var custos = 0;
        foreach (var (blingId, prod) in semPrecos)
        {
            try
            {
                var detalhe = await bling.ObterProdutoAsync(blingId, ct);
                if (detalhe?.Precos is not null) { prod.PrecoCusto = detalhe.Precos.Custo; custos++; }
            }
            catch (BlingException ex)
            {
                // Custo e secundario: falhar aqui nao pode derrubar o sync do produto.
                log.LogWarning(ex, "Nao foi possivel ler o custo do produto {BlingId} no Bling.", blingId);
            }
        }
        if (semPrecos.Count > 0) log.LogInformation("Custos lidos do detalhe: {Lidos}/{Total}", custos, semPrecos.Count);

        await db.SaveChangesAsync(ct);
        return await Concluir(Recursos.Produtos, ins, upd, sw, inicio, ct);
    }

    public async Task<SyncResumo> SyncPedidosAsync(CancellationToken ct = default)
    {
        // Pedido so ganha canal se a loja do Bling ja estiver vinculada; e o pedido nao e revisitado ate mudar no Bling.
        // O job de pedidos roda a cada 10 min e o de canais 1x/dia: numa instalacao nova, vincula os canais antes.
        if (!await db.CanaisLojasBling.AnyAsync(ct)) await SyncCanaisAsync(ct);

        var sw = Stopwatch.StartNew();
        var inicio = clock.GetUtcNow();
        var estado = await Estado(Recursos.Pedidos, ct);

        DateTime? dataInicial = null, alteracao = null;
        if (estado.CursorData is { } cursor)
            alteracao = Fuso.Converter(cursor.AddDays(-1)).DateTime;   // janela de sobreposicao de 1 dia
        else
            dataInicial = Fuso.Converter(inicio.AddDays(-_o.CargaInicialDias)).DateTime.Date;

        var canais = await db.CanaisLojasBling.ToDictionaryAsync(l => l.BlingLojaId, l => l.CanalId, ct);
        var produtosPorBling = await db.Produtos.Where(p => p.BlingId != null)
            .ToDictionaryAsync(p => p.BlingId!.Value, p => p.Id, ct);
        var produtosPorSku = (await db.Produtos.Where(p => p.Sku != "").Select(p => new { p.Sku, p.Id }).ToListAsync(ct))
            .GroupBy(p => p.Sku).ToDictionary(g => g.Key, g => g.First().Id);
        var taxas = await db.CanalTaxas.ToDictionaryAsync(t => t.CanalId, ct);
        var custos = await db.Produtos.Where(p => p.PrecoCusto != null).ToDictionaryAsync(p => p.Id, p => p.PrecoCusto!.Value, ct);

        int ins = 0, upd = 0, lote = 0;
        await foreach (var r in bling.ListarPedidosAsync(dataInicial, alteracao, ct))
        {
            var pedido = await db.Pedidos.Include(p => p.Itens).Include(p => p.Financeiro)
                .FirstOrDefaultAsync(p => p.BlingId == r.Id, ct);
            var situacao = NomeSituacao(r.Situacao);

            // Sem mudanca de situacao/total e com itens ja gravados: evita a chamada de detalhe.
            // O Bling so devolve na listagem pedidos alterados desde o cursor: sempre rebusca o detalhe
            // (itens, frete e desconto podem mudar sem alterar situacao/total).
            var d = await bling.ObterPedidoAsync(r.Id, ct);
            if (d is null) continue;

            var novo = pedido is null;
            if (novo) { pedido = new Pedido { BlingId = r.Id, Origem = OrigemPedido.Bling }; db.Pedidos.Add(pedido); }
            Aplicar(pedido!, d, situacao, canais, inicio);

            // O custo "congelado" na primeira venda e preservado entre re-syncs (CMV historico).
            var congelado = pedido!.Itens.Where(i => i.ProdutoId != null && i.CustoUnitario != null)
                .GroupBy(i => i.ProdutoId!.Value).ToDictionary(g => g.Key, g => g.First().CustoUnitario!.Value);
            pedido.Itens.Clear();
            foreach (var i in d.Itens)
            {
                int? pid = i.Produto?.Id is { } bid && produtosPorBling.TryGetValue(bid, out var x) ? x
                    : i.Codigo is { } sku && produtosPorSku.TryGetValue(sku, out var y) ? y : null;
                pedido.Itens.Add(new PedidoItem
                {
                    ProdutoId = pid, Sku = i.Codigo ?? "", Descricao = i.Descricao ?? "",
                    Quantidade = i.Quantidade, ValorUnitario = i.Valor, Desconto = i.Desconto,
                    CustoUnitario = pid is { } k ? (congelado.TryGetValue(k, out var cg) ? cg : custos.TryGetValue(k, out var cu) ? cu : null) : null,
                });
            }

            // Taxas estimadas por canal, so quando ainda nao ha dado real (bling/relatorio).
            if (pedido.CanalId is { } cid && (pedido.Financeiro is null || pedido.Financeiro.Origem == OrigemFinanceiro.Estimado))
            {
                taxas.TryGetValue(cid, out var t);
                var (com, imp) = MargemCalculator.Estimar(pedido.TotalProdutos, t, pedido.Itens.Sum(i => i.Quantidade));
                pedido.Financeiro ??= new PedidoFinanceiro();
                pedido.Financeiro.Comissao = com;
                pedido.Financeiro.Impostos = imp;
                pedido.Financeiro.Origem = OrigemFinanceiro.Estimado;
            }

            if (novo) ins++; else upd++;
            if (++lote % 50 == 0) await db.SaveChangesAsync(ct);
        }
        await db.SaveChangesAsync(ct);
        return await Concluir(Recursos.Pedidos, ins, upd, sw, inicio, ct);
    }

    public async Task<SyncResumo> SyncEstoqueAsync(CancellationToken ct = default) =>
        await SyncEstoqueAsync(null, ct);

    /// <summary>Atualiza saldos; com ids, so desses produtos (usado apos lancar movimentacao).</summary>
    public async Task<SyncResumo> SyncEstoqueAsync(IReadOnlyCollection<int>? produtoIds, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var inicio = clock.GetUtcNow();
        var q = db.Produtos.Where(p => p.BlingId != null && p.Ativo);
        if (produtoIds is not null) q = q.Where(p => produtoIds.Contains(p.Id));
        var produtos = await q.ToListAsync(ct);
        var porBling = produtos.ToDictionary(p => p.BlingId!.Value);
        var saldos = await db.EstoqueSaldos.ToDictionaryAsync(s => s.ProdutoId, ct);

        int ins = 0, upd = 0;
        await foreach (var s in bling.ListarSaldosAsync(porBling.Keys, ct))
        {
            if (s.Produto?.Id is not { } bid || !porBling.TryGetValue(bid, out var prod)) continue;
            if (!saldos.TryGetValue(prod.Id, out var saldo))
            {
                saldo = new EstoqueSaldo { ProdutoId = prod.Id };
                db.EstoqueSaldos.Add(saldo); saldos[prod.Id] = saldo; ins++;
            }
            else upd++;
            saldo.Saldo = s.SaldoFisicoTotal;
            saldo.AtualizadoEm = inicio;
        }
        await db.SaveChangesAsync(ct);
        return produtoIds is null
            ? await Concluir(Recursos.Estoque, ins, upd, sw, inicio, ct)
            : new SyncResumo(Recursos.Estoque, ins, upd, sw.Elapsed);
    }

    private string NomeSituacao(BlingSituacao? s)
    {
        if (s is null) return "Desconhecida";
        if (s.Id is { } cid && _o.SituacaoCanceladaIds.Contains(cid)) return "Cancelado";
        if (!string.IsNullOrWhiteSpace(s.Nome)) return s.Nome!;
        if (s.Id is null) return "Desconhecida";
        return _o.Situacoes.TryGetValue(s.Id.Value, out var nome) ? nome : $"Situacao {s.Id}";
    }

    private static void Aplicar(Pedido p, BlingPedidoDetalhe d, string situacao, Dictionary<long, int> canais, DateTimeOffset agora)
    {
        p.Numero = d.Numero?.ToString(CultureInfo.InvariantCulture);
        p.NumeroLoja = d.NumeroLoja;
        p.CanalId = d.Loja?.Id is { } l && canais.TryGetValue(l, out var c) ? c : null;
        p.Data = ParseData(d.Data);
        p.Situacao = situacao;
        p.TotalProdutos = d.TotalProdutos;
        p.TotalFrete = d.Transporte?.Frete ?? 0m;
        p.TotalDesconto = d.Desconto is null ? 0m
            : string.Equals(d.Desconto.Unidade, "PERCENTUAL", StringComparison.OrdinalIgnoreCase)
                ? Math.Round(d.TotalProdutos * d.Desconto.Valor / 100m, 2) : d.Desconto.Valor;
        p.Total = d.Total;
        p.Cliente = d.Contato?.Nome;
        p.AtualizadoEmBling = agora;
        p.SincronizadoEm = agora;
    }

    private static DateTimeOffset ParseData(string? s)
    {
        if (DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
        {
            var local = DateTime.SpecifyKind(dt, DateTimeKind.Unspecified);
            return new DateTimeOffset(local, Fuso.Brasil.GetUtcOffset(local)).ToUniversalTime();
        }
        return DateTimeOffset.UtcNow;
    }

    private async Task<SyncEstado> Estado(string recurso, CancellationToken ct)
    {
        var e = await db.SyncEstados.FindAsync([recurso], ct);
        if (e is null) { e = new SyncEstado { Recurso = recurso }; db.SyncEstados.Add(e); }
        return e;
    }

    private async Task<SyncResumo> Concluir(string recurso, int ins, int upd, Stopwatch sw, DateTimeOffset inicio, CancellationToken ct)
    {
        var resumo = new SyncResumo(recurso, ins, upd, sw.Elapsed);
        var e = await Estado(recurso, ct);
        e.UltimaExecucaoOk = clock.GetUtcNow();
        e.CursorData = inicio;
        e.UltimoResumo = resumo.ToString();
        await db.SaveChangesAsync(ct);
        log.LogInformation("Sync concluido - {Resumo}", resumo);
        return resumo;
    }
}
