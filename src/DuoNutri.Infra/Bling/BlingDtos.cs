using System.Text.Json.Serialization;

namespace DuoNutri.Infra.Bling;

// DTOs com apenas os campos usados. Nomes conforme a API v3 do Bling; confirmar em developer.bling.com.br.

public class BlingLista<T>
{
    [JsonPropertyName("data")] public List<T> Data { get; set; } = new();
}

public class BlingItem<T>
{
    [JsonPropertyName("data")] public T? Data { get; set; }
}

public class BlingRef
{
    [JsonPropertyName("id")] public long? Id { get; set; }
}

public class BlingSituacao
{
    [JsonPropertyName("id")] public long? Id { get; set; }
    [JsonPropertyName("valor")] public int? Valor { get; set; }
    [JsonPropertyName("nome")] public string? Nome { get; set; }
}

public class BlingPedidoResumo
{
    [JsonPropertyName("id")] public long Id { get; set; }
    [JsonPropertyName("numero")] public long? Numero { get; set; }
    [JsonPropertyName("numeroLoja")] public string? NumeroLoja { get; set; }
    [JsonPropertyName("data")] public string? Data { get; set; }
    [JsonPropertyName("totalProdutos")] public decimal TotalProdutos { get; set; }
    [JsonPropertyName("total")] public decimal Total { get; set; }
    [JsonPropertyName("situacao")] public BlingSituacao? Situacao { get; set; }
    [JsonPropertyName("loja")] public BlingRef? Loja { get; set; }
}

public class BlingPedidoDetalhe : BlingPedidoResumo
{
    [JsonPropertyName("itens")] public List<BlingPedidoItem> Itens { get; set; } = new();
    [JsonPropertyName("transporte")] public BlingTransporte? Transporte { get; set; }
    [JsonPropertyName("desconto")] public BlingDesconto? Desconto { get; set; }
    [JsonPropertyName("contato")] public BlingContato? Contato { get; set; }
}

public class BlingPedidoItem
{
    [JsonPropertyName("codigo")] public string? Codigo { get; set; }
    [JsonPropertyName("descricao")] public string? Descricao { get; set; }
    [JsonPropertyName("quantidade")] public decimal Quantidade { get; set; }
    [JsonPropertyName("valor")] public decimal Valor { get; set; }
    [JsonPropertyName("desconto")] public decimal Desconto { get; set; }
    [JsonPropertyName("produto")] public BlingRef? Produto { get; set; }
}

public class BlingTransporte
{
    [JsonPropertyName("frete")] public decimal Frete { get; set; }
}

public class BlingDesconto
{
    [JsonPropertyName("valor")] public decimal Valor { get; set; }
    [JsonPropertyName("unidade")] public string? Unidade { get; set; }
}

public class BlingContato
{
    [JsonPropertyName("nome")] public string? Nome { get; set; }
}

public class BlingProduto
{
    [JsonPropertyName("id")] public long Id { get; set; }
    [JsonPropertyName("codigo")] public string? Codigo { get; set; }
    [JsonPropertyName("nome")] public string? Nome { get; set; }
    [JsonPropertyName("situacao")] public string? Situacao { get; set; }
    /// <summary>Ausente quando a resposta nao traz precos; nesse caso o sync nao mexe no custo gravado.</summary>
    [JsonPropertyName("precos")] public BlingPrecos? Precos { get; set; }
}

public class BlingPrecos
{
    [JsonPropertyName("preco")] public decimal? Preco { get; set; }
    [JsonPropertyName("precoCusto")] public decimal? PrecoCusto { get; set; }
    [JsonPropertyName("precoCustoMedio")] public decimal? PrecoCustoMedio { get; set; }

    /// <summary>
    /// Custo para o CMV. Prefere o custo medio (e o que a contabilidade quer); cai para o ultimo custo quando a
    /// conta nao preenche o medio. Zero conta como "sem custo": gravar 0 faria a margem parecer 100%.
    /// </summary>
    public decimal? Custo => Positivo(PrecoCustoMedio) ?? Positivo(PrecoCusto);

    private static decimal? Positivo(decimal? v) => v is > 0 ? v : null;
}

public class BlingSaldo
{
    [JsonPropertyName("produto")] public BlingRef? Produto { get; set; }
    [JsonPropertyName("saldoFisicoTotal")] public decimal SaldoFisicoTotal { get; set; }
    [JsonPropertyName("saldoVirtualTotal")] public decimal SaldoVirtualTotal { get; set; }
}

public class BlingCanal
{
    [JsonPropertyName("id")] public long Id { get; set; }
    [JsonPropertyName("descricao")] public string? Descricao { get; set; }
    [JsonPropertyName("tipo")] public string? Tipo { get; set; }
    /// <summary>1 = ativo, 2 = inativo.</summary>
    [JsonPropertyName("situacao")] public int? Situacao { get; set; }
}

public class BlingTokenResposta
{
    [JsonPropertyName("access_token")] public string AccessToken { get; set; } = "";
    [JsonPropertyName("refresh_token")] public string RefreshToken { get; set; } = "";
    [JsonPropertyName("expires_in")] public int ExpiresIn { get; set; }
}

public class BlingException(string message, int? status = null) : Exception(message)
{
    public int? StatusCode { get; } = status;
}

/// <summary>Corpo minimo de POST /produtos (confirmar campos obrigatorios na doc/conta Bling).</summary>
public record BlingProdutoNovo(string Codigo, string Nome, decimal Preco, string? Gtin, int? PesoGramas, int? AlturaCm, int? LarguraCm, int? ComprimentoCm);

public record BlingItemNovo(long? ProdutoId, string Codigo, string Descricao, decimal Quantidade, decimal Valor);

public record BlingContatoNovo(string Nome, string? Documento, string? Email, string? Telefone,
    string? Cep, string? Endereco, string? Numero, string? Complemento, string? Bairro, string? Cidade, string? Uf);

/// <summary>Corpo de POST /pedidos/vendas para pedido pago da loja propria.</summary>
public record BlingPedidoNovo(string NumeroLoja, DateTime Data, long? LojaId, BlingContatoNovo Contato,
    IReadOnlyList<BlingItemNovo> Itens, decimal Frete, decimal Desconto, string? Observacoes);

public class BlingCriado
{
    [JsonPropertyName("data")] public BlingCriadoData? Data { get; set; }
}

public class BlingCriadoData
{
    [JsonPropertyName("id")] public long Id { get; set; }
}
