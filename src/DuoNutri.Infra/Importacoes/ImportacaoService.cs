using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using DuoNutri.Core;
using DuoNutri.Infra.Data;
using DuoNutri.Infra.Services;

namespace DuoNutri.Infra.Importacoes;

public record LinhaSemPedido(int Linha, string IdPedido);

public record PreviaImportacao(string Canal, string Arquivo, string Hash, bool JaImportado, int LinhasLidas,
    int Casadas, int SemCorrespondencia, decimal TotalTaxas, decimal TotalLiquido, List<LinhaSemPedido> NaoCasadas);

public record ResultadoImportacao(int ImportacaoId, PreviaImportacao Previa);

public record ImportacaoLista(int Id, string Canal, string Arquivo, int LinhasLidas, int LinhasOk, int LinhasErro,
    DateTimeOffset CriadoEm, string CriadoPor);

public class ImportacaoService(AppDbContext db, FinanceiroService financeiro, TimeProvider clock)
{
    /// <summary>Le o arquivo, casa as linhas com pedidos ja sincronizados e devolve o resumo, sem gravar nada.</summary>
    public async Task<PreviaImportacao> PreviaAsync(int canalId, byte[] bytes, string arquivo, CancellationToken ct = default)
    {
        var (_, previa, _) = await ProcessarAsync(canalId, bytes, arquivo, ct);
        return previa;
    }

    public async Task<ResultadoImportacao> ConfirmarAsync(int canalId, byte[] bytes, string arquivo, string usuario, CancellationToken ct = default)
    {
        var (canal, previa, casadas) = await ProcessarAsync(canalId, bytes, arquivo, ct);
        if (previa.JaImportado) throw new InvalidOperationException("Este arquivo ja foi importado.");

        var imp = new Importacao
        {
            CanalId = canal.Id, Arquivo = arquivo, Hash = previa.Hash, LinhasLidas = previa.LinhasLidas,
            LinhasOk = previa.Casadas, LinhasErro = previa.SemCorrespondencia, CriadoEm = clock.GetUtcNow(), CriadoPor = usuario,
            Detalhes = JsonSerializer.Serialize(previa.NaoCasadas.Take(200)),
        };
        db.Importacoes.Add(imp);
        await db.SaveChangesAsync(ct);

        foreach (var (pedido, l) in casadas)
        {
            var f = pedido.Financeiro ??= new PedidoFinanceiro { PedidoId = pedido.Id };
            // Sobrescreve (nao soma): reimportar o mesmo pedido em outro arquivo e idempotente.
            f.Comissao = l.Comissao; f.TarifaEnvio = l.TarifaEnvio; f.CustoEnvio = l.CustoEnvio;
            f.TaxaParcelamento = l.TaxaParcelamento; f.Impostos = l.Impostos; f.Afiliados = l.Afiliados;
            f.Reembolso = l.Reembolso; f.DescontoPlataforma = l.DescontoPlataforma;
            f.ValorLiquidoRecebido = l.ValorLiquido; f.Origem = OrigemFinanceiro.Relatorio; f.ImportacaoId = imp.Id;
        }
        await db.SaveChangesAsync(ct);
        await financeiro.SincronizarLancamentosDePedidosAsync(null, ct);
        return new ResultadoImportacao(imp.Id, previa);
    }

    public async Task<List<ImportacaoLista>> ListarAsync(CancellationToken ct = default) =>
        await db.Importacoes.AsNoTracking().OrderByDescending(i => i.CriadoEm).Take(100)
            .Select(i => new ImportacaoLista(i.Id, i.Canal!.Nome, i.Arquivo, i.LinhasLidas, i.LinhasOk, i.LinhasErro, i.CriadoEm, i.CriadoPor))
            .ToListAsync(ct);

    private async Task<(Canal canal, PreviaImportacao previa, List<(Pedido, LinhaRelatorio)> casadas)> ProcessarAsync(
        int canalId, byte[] bytes, string arquivo, CancellationToken ct)
    {
        var canal = await db.Canais.FindAsync([canalId], ct) ?? throw new ArgumentException("Canal nao encontrado.");
        var parser = Parsers.Obter(canal.Nome);
        var linhas = parser.Ler(Tabela.Ler(bytes, arquivo));
        var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        var ja = await db.Importacoes.AnyAsync(i => i.Hash == hash, ct);

        // Varias linhas do mesmo pedido (ex.: pacote com varios itens) sao somadas.
        var agrupadas = linhas.GroupBy(l => l.IdPedido).Select(g =>
        {
            var p = g.First();
            return new LinhaRelatorio
            {
                Numero = p.Numero, IdPedido = p.IdPedido, Data = p.Data,
                Comissao = g.Sum(x => x.Comissao), TarifaEnvio = g.Sum(x => x.TarifaEnvio), CustoEnvio = g.Sum(x => x.CustoEnvio),
                TaxaParcelamento = g.Sum(x => x.TaxaParcelamento), Impostos = g.Sum(x => x.Impostos),
                Afiliados = g.Sum(x => x.Afiliados), Reembolso = g.Sum(x => x.Reembolso),
                DescontoPlataforma = g.Sum(x => x.DescontoPlataforma),
                ValorLiquido = g.Any(x => x.ValorLiquido != null) ? g.Sum(x => x.ValorLiquido ?? 0m) : null,
            };
        }).ToList();

        var ids = agrupadas.Select(l => l.IdPedido).ToList();
        var pedidos = await db.Pedidos.Include(p => p.Financeiro)
            .Where(p => p.CanalId == canal.Id && ((p.NumeroLoja != null && ids.Contains(p.NumeroLoja)) || (p.Numero != null && ids.Contains(p.Numero))))
            .ToListAsync(ct);
        var porId = new Dictionary<string, Pedido>();
        foreach (var p in pedidos)
        {
            if (p.NumeroLoja != null) porId.TryAdd(p.NumeroLoja, p);
            if (p.Numero != null) porId.TryAdd(p.Numero, p);
        }

        var casadas = new List<(Pedido, LinhaRelatorio)>();
        var semPedido = new List<LinhaSemPedido>();
        foreach (var l in agrupadas)
        {
            if (porId.TryGetValue(l.IdPedido, out var ped)) casadas.Add((ped, l));
            else semPedido.Add(new LinhaSemPedido(l.Numero, l.IdPedido));
        }

        var previa = new PreviaImportacao(canal.Nome, arquivo, hash, ja, linhas.Count, casadas.Count, semPedido.Count,
            casadas.Sum(c => c.Item2.Comissao + c.Item2.TarifaEnvio + c.Item2.CustoEnvio + c.Item2.TaxaParcelamento + c.Item2.Impostos + c.Item2.Afiliados),
            casadas.Sum(c => c.Item2.ValorLiquido ?? 0m), semPedido);
        return (canal, previa, casadas);
    }
}
