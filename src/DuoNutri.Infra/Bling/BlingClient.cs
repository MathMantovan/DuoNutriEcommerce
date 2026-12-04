using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace DuoNutri.Infra.Bling;

public interface IBlingClient
{
    IAsyncEnumerable<BlingPedidoResumo> ListarPedidosAsync(DateTime? dataInicial, DateTime? dataAlteracaoInicial, CancellationToken ct = default);
    Task<BlingPedidoDetalhe?> ObterPedidoAsync(long id, CancellationToken ct = default);
    IAsyncEnumerable<BlingProduto> ListarProdutosAsync(DateTime? dataAlteracaoInicial, CancellationToken ct = default);
    /// <summary>GET /produtos/{id}. A listagem nao traz "precos"; o detalhe traz, e e de onde vem o custo.</summary>
    Task<BlingProduto?> ObterProdutoAsync(long id, CancellationToken ct = default);
    IAsyncEnumerable<BlingSaldo> ListarSaldosAsync(IEnumerable<long> idsProdutos, CancellationToken ct = default);
    IAsyncEnumerable<BlingCanal> ListarCanaisAsync(CancellationToken ct = default);
    Task LancarEstoqueAsync(long produtoId, char operacao, decimal quantidade, decimal? custo, string? observacao, CancellationToken ct = default);
    /// <summary>POST /produtos. Devolve o id do produto criado no Bling.</summary>
    Task<long> CriarProdutoAsync(BlingProdutoNovo produto, CancellationToken ct = default);
    /// <summary>POST /pedidos/vendas. Devolve o id do pedido criado no Bling.</summary>
    Task<long> CriarPedidoVendaAsync(BlingPedidoNovo pedido, CancellationToken ct = default);
}

public class BlingClient(HttpClient http, IOptions<BlingOptions> options) : IBlingClient
{
    private const int Limite = 100;
    private readonly BlingOptions _o = options.Value;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public IAsyncEnumerable<BlingPedidoResumo> ListarPedidosAsync(DateTime? dataInicial, DateTime? dataAlteracaoInicial, CancellationToken ct = default)
    {
        var q = new List<string>();
        if (dataInicial is { } di) q.Add($"dataInicial={di:yyyy-MM-dd}");
        if (dataAlteracaoInicial is { } da) q.Add($"dataAlteracaoInicial={Uri.EscapeDataString(da.ToString("yyyy-MM-dd HH:mm:ss"))}");
        return Paginar<BlingPedidoResumo>("/pedidos/vendas", q, ct);
    }

    public async Task<BlingPedidoDetalhe?> ObterPedidoAsync(long id, CancellationToken ct = default)
    {
        var r = await GetAsync<BlingItem<BlingPedidoDetalhe>>($"/pedidos/vendas/{id}", ct);
        return r?.Data;
    }

    public async Task<BlingProduto?> ObterProdutoAsync(long id, CancellationToken ct = default)
    {
        var r = await GetAsync<BlingItem<BlingProduto>>($"/produtos/{id}", ct);
        return r?.Data;
    }

    public IAsyncEnumerable<BlingProduto> ListarProdutosAsync(DateTime? dataAlteracaoInicial, CancellationToken ct = default)
    {
        var q = new List<string>();
        if (dataAlteracaoInicial is { } da) q.Add($"dataAlteracaoInicial={Uri.EscapeDataString(da.ToString("yyyy-MM-dd HH:mm:ss"))}");
        return Paginar<BlingProduto>("/produtos", q, ct);
    }

    public async IAsyncEnumerable<BlingSaldo> ListarSaldosAsync(IEnumerable<long> idsProdutos, [EnumeratorCancellation] CancellationToken ct = default)
    {
        foreach (var lote in idsProdutos.Chunk(50))
        {
            var q = lote.Select(i => $"idsProdutos[]={i}").ToList();
            var r = await GetAsync<BlingLista<BlingSaldo>>("/estoques/saldos?" + string.Join("&", q), ct);
            foreach (var s in r?.Data ?? []) yield return s;
        }
    }

    public IAsyncEnumerable<BlingCanal> ListarCanaisAsync(CancellationToken ct = default) =>
        Paginar<BlingCanal>("/canais-venda", [], ct);

    /// <summary>operacao: 'B' balanco, 'E' entrada, 'S' saida (confirmar na doc de POST /estoques).</summary>
    public async Task LancarEstoqueAsync(long produtoId, char operacao, decimal quantidade, decimal? custo, string? observacao, CancellationToken ct = default)
    {
        var corpo = new Dictionary<string, object?>
        {
            ["produto"] = new { id = produtoId },
            ["operacao"] = operacao.ToString(),
            ["quantidade"] = quantidade,
            ["observacoes"] = observacao,
        };
        if (custo is not null) { corpo["custo"] = custo; corpo["preco"] = custo; }
        if (_o.DepositoId is { } dep) corpo["deposito"] = new { id = dep };

        using var req = new HttpRequestMessage(HttpMethod.Post, Url("/estoques"))
        {
            Content = new StringContent(JsonSerializer.Serialize(corpo, Json), Encoding.UTF8, "application/json"),
        };
        using var resp = await http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode)
            throw new BlingException($"POST /estoques falhou (HTTP {(int)resp.StatusCode}): {await Resumo(resp, ct)}", (int)resp.StatusCode);
    }

    public async Task<long> CriarProdutoAsync(BlingProdutoNovo p, CancellationToken ct = default)
    {
        var corpo = new Dictionary<string, object?>
        {
            ["nome"] = p.Nome, ["codigo"] = p.Codigo, ["preco"] = p.Preco,
            ["tipo"] = "P", ["situacao"] = "A", ["formato"] = "S",
            ["gtin"] = p.Gtin,
            ["pesoBruto"] = p.PesoGramas is { } g ? g / 1000m : null,
            ["dimensoes"] = new { largura = p.LarguraCm, altura = p.AlturaCm, profundidade = p.ComprimentoCm },
        };
        return await PostCriarAsync("/produtos", corpo, ct);
    }

    public async Task<long> CriarPedidoVendaAsync(BlingPedidoNovo p, CancellationToken ct = default)
    {
        var c = p.Contato;
        var corpo = new Dictionary<string, object?>
        {
            ["numeroLoja"] = p.NumeroLoja,
            ["data"] = p.Data.ToString("yyyy-MM-dd"),
            ["loja"] = p.LojaId is { } l ? new { id = l } : null,
            ["contato"] = new
            {
                nome = c.Nome, numeroDocumento = c.Documento, email = c.Email, telefone = c.Telefone,
                endereco = new { endereco = c.Endereco, numero = c.Numero, complemento = c.Complemento, bairro = c.Bairro, cep = c.Cep, municipio = c.Cidade, uf = c.Uf },
            },
            ["itens"] = p.Itens.Select(i => new
            {
                codigo = i.Codigo, descricao = i.Descricao, quantidade = i.Quantidade, valor = i.Valor,
                produto = i.ProdutoId is { } pid ? new { id = pid } : null,
            }).ToList(),
            ["transporte"] = new { frete = p.Frete },
            ["desconto"] = new { valor = p.Desconto, unidade = "REAL" },
            ["observacoes"] = p.Observacoes,
        };
        return await PostCriarAsync("/pedidos/vendas", corpo, ct);
    }

    private async Task<long> PostCriarAsync(string caminho, object corpo, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, Url(caminho))
        {
            Content = new StringContent(JsonSerializer.Serialize(corpo, Json), Encoding.UTF8, "application/json"),
        };
        using var resp = await http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode)
            throw new BlingException($"POST {caminho} falhou (HTTP {(int)resp.StatusCode}): {await Resumo(resp, ct)}", (int)resp.StatusCode);
        var r = await resp.Content.ReadFromJsonAsync<BlingCriado>(Json, ct);
        return r?.Data?.Id ?? throw new BlingException($"POST {caminho}: resposta sem id.", (int)resp.StatusCode);
    }

    private async IAsyncEnumerable<T> Paginar<T>(string caminho, List<string> filtros, [EnumeratorCancellation] CancellationToken ct)
    {
        for (var pagina = 1; ; pagina++)
        {
            var q = new List<string>(filtros) { $"pagina={pagina}", $"limite={Limite}" };
            var r = await GetAsync<BlingLista<T>>($"{caminho}?{string.Join("&", q)}", ct);
            if (r is null || r.Data.Count == 0) yield break;
            foreach (var item in r.Data) yield return item;
        }
    }

    private async Task<T?> GetAsync<T>(string caminho, CancellationToken ct)
    {
        using var resp = await http.GetAsync(Url(caminho), ct);
        // Algumas listagens devolvem 404 quando nao ha registros na pagina.
        if (resp.StatusCode == System.Net.HttpStatusCode.NotFound) return default;
        if (!resp.IsSuccessStatusCode)
            throw new BlingException($"GET {caminho.Split('?')[0]} falhou (HTTP {(int)resp.StatusCode}): {await Resumo(resp, ct)}", (int)resp.StatusCode);
        return await resp.Content.ReadFromJsonAsync<T>(Json, ct);
    }

    private string Url(string caminho) => _o.ApiBase.TrimEnd('/') + caminho;

    private static async Task<string> Resumo(HttpResponseMessage r, CancellationToken ct)
    {
        var s = await r.Content.ReadAsStringAsync(ct);
        return s.Length > 300 ? s[..300] : s;
    }
}
