namespace DuoNutri.Infra.Bling;

public class BlingOptions
{
    public const string Secao = "Bling";

    public string ClientId { get; set; } = "";
    public string ClientSecret { get; set; } = "";
    public string RedirectUri { get; set; } = "";
    public string AuthorizeUrl { get; set; } = "https://www.bling.com.br/Api/v3/oauth/authorize";
    public string TokenUrl { get; set; } = "https://www.bling.com.br/Api/v3/oauth/token";
    public string ApiBase { get; set; } = "https://api.bling.com.br/Api/v3";

    /// <summary>Quando true, movimentacoes sao salvas mas NAO enviadas ao Bling.</summary>
    public bool ReadOnly { get; set; } = true;

    /// <summary>Deposito usado nos lancamentos de estoque (POST /estoques). Confirmar na doc/conta.</summary>
    public long? DepositoId { get; set; }

    public double RequestsPerSecond { get; set; } = 3;
    public int MaxRetries { get; set; } = 4;
    public int RetryBaseDelayMs { get; set; } = 1000;
    public int TimeoutSeconds { get; set; } = 30;
    public int RefreshMarginMinutes { get; set; } = 5;

    /// <summary>
    /// IDs de situacao de pedido considerados cancelados. O Bling lista a situacao so por id;
    /// confirmar os ids da conta (situacoes do modulo Vendas) e ajustar.
    /// </summary>
    public long[] SituacaoCanceladaIds { get; set; } = [12];

    /// <summary>Id da loja do e-commerce proprio no Bling (Multilojas); mapeia para o canal "Loja Propria".</summary>
    public long? LojaProprioId { get; set; }

    public int CargaInicialDias { get; set; } = 90;
}
