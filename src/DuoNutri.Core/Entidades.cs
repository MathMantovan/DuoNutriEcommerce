namespace DuoNutri.Core;

public enum TipoMovimentacao { Entrada, Saida, Ajuste }
public enum SyncStatus { Pendente, Ok, Erro }
public enum TipoLancamento { Entrada, Saida }
public enum StatusLancamento { Pago, Pendente, Cancelado }
public enum OrigemLancamento { Manual, Bling, Importacao, Pedido }
public enum OrigemPedido { Bling, Local, Loja }
public enum OrigemFinanceiro { Bling, Relatorio, Estimado, Gateway }

public class BlingToken
{
    public int Id { get; set; }
    public string AccessToken { get; set; } = "";
    public string RefreshToken { get; set; } = "";
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class Canal
{
    public int Id { get; set; }
    public string Nome { get; set; } = "";
    public string Tipo { get; set; } = "";
    /// <summary>Lojas (canais de venda) do Bling que caem neste canal. Ex.: "TikTok" e "TikTok Shop" -> TikTok.</summary>
    public List<CanalLojaBling> LojasBling { get; set; } = [];
}

/// <summary>Uma loja/canal de venda do Bling e o canal ao qual seus pedidos pertencem. Um canal pode ter varias.</summary>
public class CanalLojaBling
{
    /// <summary>Id do canal de venda no Bling (chave).</summary>
    public long BlingLojaId { get; set; }
    public int CanalId { get; set; }
    public string Descricao { get; set; } = "";
    /// <summary>Situacao no Bling (1 = ativa). Lojas inativas continuam mapeadas para os pedidos antigos.</summary>
    public bool Ativa { get; set; } = true;
}

public class Produto
{
    public int Id { get; set; }
    public long? BlingId { get; set; }
    public string Sku { get; set; } = "";
    public string Nome { get; set; } = "";
    /// <summary>
    /// Espelho do custo no Bling (como <see cref="EstoqueSaldo"/> e do saldo): o sync grava, o admin nao edita.
    /// O CMV de um pedido usa o custo gravado no item; este aqui e o valor atual, usado quando o item nao tem.
    /// </summary>
    public decimal? PrecoCusto { get; set; }
    public int EstoqueMinimo { get; set; }
    public bool Ativo { get; set; } = true;
    public DateTimeOffset AtualizadoEm { get; set; }
    public string? Ean { get; set; }
    public int? PesoGramas { get; set; }
    public int? AlturaCm { get; set; }
    public int? LarguraCm { get; set; }
    public int? ComprimentoCm { get; set; }
    /// <summary>Situacao do cadastro no Bling para SKUs criados no admin.</summary>
    public StatusBling StatusBling { get; set; } = StatusBling.Ok;
    public string? BlingErro { get; set; }
}

public enum StatusBling { Ok, Pendente, Erro }

public class EstoqueSaldo
{
    public int ProdutoId { get; set; }
    public decimal Saldo { get; set; }
    public DateTimeOffset AtualizadoEm { get; set; }
}

public class Pedido
{
    public int Id { get; set; }
    public long? BlingId { get; set; }
    public OrigemPedido Origem { get; set; } = OrigemPedido.Bling;
    public string? Numero { get; set; }
    public string? NumeroLoja { get; set; }
    public int? CanalId { get; set; }
    public Canal? Canal { get; set; }
    public DateTimeOffset Data { get; set; }
    public string Situacao { get; set; } = "";
    public decimal TotalProdutos { get; set; }
    public decimal TotalFrete { get; set; }
    public decimal TotalDesconto { get; set; }
    public decimal Total { get; set; }
    public string? Cliente { get; set; }
    public string? FormaPagamento { get; set; }
    public DateTimeOffset? AtualizadoEmBling { get; set; }
    public DateTimeOffset SincronizadoEm { get; set; }
    public List<PedidoItem> Itens { get; set; } = new();
    public PedidoFinanceiro? Financeiro { get; set; }
}

public static class Situacoes
{
    public static bool EhCancelado(string? s) =>
        !string.IsNullOrEmpty(s) && s.Contains("cancel", StringComparison.OrdinalIgnoreCase);
}

public class PedidoItem
{
    public int Id { get; set; }
    public int PedidoId { get; set; }
    public int? ProdutoId { get; set; }
    public Produto? Produto { get; set; }
    public string Sku { get; set; } = "";
    public string Descricao { get; set; } = "";
    public decimal Quantidade { get; set; }
    public decimal ValorUnitario { get; set; }
    public decimal Desconto { get; set; }
    /// <summary>Custo unitario no momento da venda (CMV historico). Reprocessar o passado nao muda a margem.</summary>
    public decimal? CustoUnitario { get; set; }
}

public class Movimentacao
{
    public int Id { get; set; }
    public int ProdutoId { get; set; }
    public Produto? Produto { get; set; }
    public TipoMovimentacao Tipo { get; set; }
    public decimal Quantidade { get; set; }
    public decimal? CustoUnitario { get; set; }
    public string? Observacao { get; set; }
    public DateTimeOffset CriadoEm { get; set; }
    public string CriadoPor { get; set; } = "";
    public SyncStatus BlingSyncStatus { get; set; } = SyncStatus.Pendente;
    public string? BlingErro { get; set; }
}

public class SyncEstado
{
    public string Recurso { get; set; } = "";
    public DateTimeOffset? UltimaExecucaoOk { get; set; }
    public DateTimeOffset? CursorData { get; set; }
    public string? UltimoResumo { get; set; }
}

public class PedidoFinanceiro
{
    public int PedidoId { get; set; }
    public decimal Comissao { get; set; }
    public decimal TarifaEnvio { get; set; }
    public decimal CustoEnvio { get; set; }
    public decimal TaxaParcelamento { get; set; }
    public decimal Impostos { get; set; }
    public decimal Afiliados { get; set; }
    public decimal Reembolso { get; set; }
    public decimal DescontoPlataforma { get; set; }
    public decimal? ValorLiquidoRecebido { get; set; }
    public OrigemFinanceiro Origem { get; set; }
    public int? ImportacaoId { get; set; }
}

public class CanalTaxas
{
    public int CanalId { get; set; }
    public decimal ComissaoPct { get; set; }
    public decimal TaxaFixa { get; set; }
    /// <summary>true: a taxa fixa e cobrada por unidade vendida (ex.: Mercado Livre em itens baratos); false: por pedido.</summary>
    public bool TaxaFixaPorItem { get; set; }
    public decimal ImpostoPct { get; set; }
}

// ---------- Embalagem ----------
// A compra entra no caixa como lancamento ("Embalagens e Papelaria") e vira estoque; so o que e USADO no dia
// vira custo dos pedidos daquele dia. Comprar R$ 800 nao joga R$ 800 na margem de um dia so.

/// <summary>Tipo de embalagem no inventario (Caixa G, Sacola PP...). Saldo e valor unitario medio.</summary>
public class EmbalagemItem
{
    public int Id { get; set; }
    public string Nome { get; set; } = "";
    /// <summary>Saldo em unidades. Sobe com a compra, desce com o uso.</summary>
    public int Quantidade { get; set; }
    /// <summary>Custo medio ponderado: compras a precos diferentes nao apagam o custo do que ja estava.</summary>
    public decimal ValorUnitario { get; set; }
    public bool Ativo { get; set; } = true;
    public DateTimeOffset CriadoEm { get; set; }
}

/// <summary>Um lancamento de compra repartido nos tipos de embalagem que ele pagou.</summary>
public class EmbalagemCompra
{
    public int Id { get; set; }
    public int LancamentoId { get; set; }
    public Lancamento? Lancamento { get; set; }
    public DateOnly Data { get; set; }
    public DateTimeOffset CriadoEm { get; set; }
    public string CriadoPor { get; set; } = "";
    public List<EmbalagemCompraItem> Itens { get; set; } = [];
}

public class EmbalagemCompraItem
{
    public int Id { get; set; }
    public int CompraId { get; set; }
    public int ItemId { get; set; }
    public EmbalagemItem? Item { get; set; }
    public int Quantidade { get; set; }
    public decimal ValorUnitario { get; set; }
}

/// <summary>Uso de embalagem num dia. E daqui que sai o custo de embalagem da margem e do DRE.</summary>
public class EmbalagemUso
{
    public int Id { get; set; }
    public DateOnly Data { get; set; }
    public DateTimeOffset CriadoEm { get; set; }
    public string CriadoPor { get; set; } = "";
    public string? Observacao { get; set; }
    public List<EmbalagemUsoItem> Itens { get; set; } = [];
}

public class EmbalagemUsoItem
{
    public int Id { get; set; }
    public int UsoId { get; set; }
    public int ItemId { get; set; }
    public EmbalagemItem? Item { get; set; }
    public int Quantidade { get; set; }
    /// <summary>Custo no momento do uso. Gravado aqui para compra nova nao mudar o custo de um dia fechado.</summary>
    public decimal ValorUnitario { get; set; }
}

public class Categoria
{
    public int Id { get; set; }
    public string Nome { get; set; } = "";
    public TipoLancamento Tipo { get; set; }
    public bool Ativa { get; set; } = true;
}

public class Lancamento
{
    public int Id { get; set; }
    public DateOnly Data { get; set; }
    public int CategoriaId { get; set; }
    public Categoria? Categoria { get; set; }
    public TipoLancamento Tipo { get; set; }
    public string Descricao { get; set; } = "";
    public string? Contraparte { get; set; }
    public decimal Valor { get; set; }
    public StatusLancamento Status { get; set; } = StatusLancamento.Pago;
    public string? Observacao { get; set; }
    public int? PedidoId { get; set; }
    public int? MovimentacaoId { get; set; }
    public OrigemLancamento Origem { get; set; } = OrigemLancamento.Manual;
}

public class Importacao
{
    public int Id { get; set; }
    public int CanalId { get; set; }
    public Canal? Canal { get; set; }
    public string Arquivo { get; set; } = "";
    public string Hash { get; set; } = "";
    public int LinhasLidas { get; set; }
    public int LinhasOk { get; set; }
    public int LinhasErro { get; set; }
    public string? Detalhes { get; set; }
    public DateTimeOffset CriadoEm { get; set; }
    public string CriadoPor { get; set; } = "";
}

/// <summary>Ficha de vitrine (loja): agrupa SKUs. Estoque e cadastro do SKU vem do Bling.</summary>
public class CatalogProduct
{
    public int Id { get; set; }
    public string Slug { get; set; } = "";
    public string Nome { get; set; } = "";
    public string Descricao { get; set; } = "";
    public string Marca { get; set; } = "";
    /// <summary>proteina | creatina | pre | vitamina | kit ...</summary>
    public string Categoria { get; set; } = "";
    public string? SeoTitulo { get; set; }
    public string? SeoDescricao { get; set; }
    public bool Publicado { get; set; }
    public DateTimeOffset CriadoEm { get; set; }
    public DateTimeOffset AtualizadoEm { get; set; }
    public List<SkuVitrine> Skus { get; set; } = [];
    public List<ProductImage> Imagens { get; set; } = [];
}

public class SkuVitrine
{
    public int Id { get; set; }
    public int CatalogProductId { get; set; }
    public int ProdutoId { get; set; }
    public Produto? Produto { get; set; }
    /// <summary>Texto exibido na variante (ex.: "Chocolate 900 g").</summary>
    public string Rotulo { get; set; } = "";
    public decimal Preco { get; set; }
    public decimal? PrecoDe { get; set; }
    public int EstoqueSeguranca { get; set; }
    public int Ordem { get; set; }
    public bool Ativo { get; set; } = true;
}

public class ProductImage
{
    public int Id { get; set; }
    public int CatalogProductId { get; set; }
    public string Url { get; set; } = "";
    public string Alt { get; set; } = "";
    public int Ordem { get; set; }
}

public static class EstoqueVitrine
{
    /// <summary>Disponivel na loja = saldo do Bling - estoque de seguranca - reservas abertas (nunca negativo).</summary>
    public static int Disponivel(decimal saldoBling, int seguranca, int reservado) =>
        (int)Math.Max(0, Math.Floor(saldoBling) - seguranca - reservado);
}

public static class Slug
{
    public static string De(string texto)
    {
        var norm = texto.Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder();
        foreach (var c in norm)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : '-');
        }
        return System.Text.RegularExpressions.Regex.Replace(sb.ToString(), "-{2,}", "-").Trim('-');
    }
}

public enum StatusReserva { Ativa, Confirmada, Liberada, Expirada }

/// <summary>Reserva de estoque enquanto o pagamento do checkout nao e confirmado.</summary>
public class ReservaEstoque
{
    public int Id { get; set; }
    /// <summary>Id do PedidoLoja dono da reserva.</summary>
    public int PedidoLojaId { get; set; }
    public int ProdutoId { get; set; }
    public int Quantidade { get; set; }
    public StatusReserva Status { get; set; } = StatusReserva.Ativa;
    public DateTimeOffset CriadoEm { get; set; }
    public DateTimeOffset ExpiraEm { get; set; }
}

public enum StatusPedidoLoja { AguardandoPagamento, Pago, Cancelado, Expirado, Reembolsado }
public enum MetodoPagamento { Pix, Cartao }

/// <summary>Pedido do checkout da loja. O Pedido (financeiro/dashboards) so e criado quando o pagamento e aprovado.</summary>
public class PedidoLoja
{
    public int Id { get; set; }
    public string Numero { get; set; } = "";
    /// <summary>Segredo para o cliente consultar o proprio pedido sem login.</summary>
    public string Token { get; set; } = "";
    public StatusPedidoLoja Status { get; set; } = StatusPedidoLoja.AguardandoPagamento;
    public string? MotivoStatus { get; set; }
    public string Nome { get; set; } = "";
    public string Email { get; set; } = "";
    public string Documento { get; set; } = "";
    public string? Telefone { get; set; }
    public string Cep { get; set; } = "";
    public string Logradouro { get; set; } = "";
    public string NumeroEndereco { get; set; } = "";
    public string? Complemento { get; set; }
    public string Bairro { get; set; } = "";
    public string Cidade { get; set; } = "";
    public string Uf { get; set; } = "";
    public decimal Subtotal { get; set; }
    public decimal Frete { get; set; }
    public decimal Total { get; set; }
    public MetodoPagamento Metodo { get; set; }
    public int Parcelas { get; set; } = 1;
    public string? PagamentoId { get; set; }
    public string? PixCopiaECola { get; set; }
    public string? PixQrCodeBase64 { get; set; }
    public DateTimeOffset? PixExpiraEm { get; set; }
    public DateTimeOffset CriadoEm { get; set; }
    public DateTimeOffset ExpiraEm { get; set; }
    public DateTimeOffset? PagoEm { get; set; }
    /// <summary>Pedido financeiro criado apos a aprovacao.</summary>
    public int? PedidoId { get; set; }
    public StatusBling BlingStatus { get; set; } = StatusBling.Pendente;
    public string? BlingErro { get; set; }
    public List<PedidoLojaItem> Itens { get; set; } = [];
}

public class PedidoLojaItem
{
    public int Id { get; set; }
    public int PedidoLojaId { get; set; }
    public int ProdutoId { get; set; }
    public string Codigo { get; set; } = "";
    public string Descricao { get; set; } = "";
    public int Quantidade { get; set; }
    public decimal ValorUnitario { get; set; }
}

public static class Documento
{
    public static string Digitos(string? s) => new((s ?? "").Where(char.IsDigit).ToArray());

    public static bool CpfValido(string? cpf)
    {
        var d = Digitos(cpf);
        if (d.Length != 11 || d.Distinct().Count() == 1) return false;
        for (var t = 9; t < 11; t++)
        {
            var soma = 0;
            for (var i = 0; i < t; i++) soma += (d[i] - '0') * (t + 1 - i);
            var dv = soma * 10 % 11 % 10;
            if (dv != d[t] - '0') return false;
        }
        return true;
    }
}
