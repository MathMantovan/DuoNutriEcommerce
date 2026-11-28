namespace DuoNutri.Core;

public enum TipoMovimentacao { Entrada, Saida, Ajuste }
public enum SyncStatus { Pendente, Ok, Erro }
public enum TipoLancamento { Entrada, Saida }
public enum StatusLancamento { Pago, Pendente, Cancelado }
public enum OrigemLancamento { Manual, Bling, Importacao, Pedido }
public enum OrigemPedido { Bling, Local }
public enum OrigemFinanceiro { Bling, Relatorio, Estimado }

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
    public long? BlingLojaId { get; set; }
    public string Nome { get; set; } = "";
    public string Tipo { get; set; } = "";
}

public class Produto
{
    public int Id { get; set; }
    public long? BlingId { get; set; }
    public string Sku { get; set; } = "";
    public string Nome { get; set; } = "";
    /// <summary>Cadastrado no sistema; o sync do Bling nunca sobrescreve.</summary>
    public decimal? PrecoCusto { get; set; }
    public int EstoqueMinimo { get; set; }
    public bool Ativo { get; set; } = true;
    public DateTimeOffset AtualizadoEm { get; set; }
}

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
    public decimal ImpostoPct { get; set; }
}

public class EmbalagemCusto
{
    public int Id { get; set; }
    public DateOnly Data { get; set; }
    public int? CanalId { get; set; }
    public decimal Valor { get; set; }
    public string? Observacao { get; set; }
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
