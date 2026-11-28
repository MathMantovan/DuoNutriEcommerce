using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace DuoNutri.Infra.Pagamentos;

public class MercadoPagoOptions
{
    public const string Secao = "MercadoPago";
    public string AccessToken { get; set; } = "";
    /// <summary>Chave publica (usada pelo front no Bricks). Exposta em GET /store/config.</summary>
    public string PublicKey { get; set; } = "";
    /// <summary>Segredo do webhook (Suas integracoes > Webhooks), para validar x-signature.</summary>
    public string WebhookSecret { get; set; } = "";
    public string ApiBase { get; set; } = "https://api.mercadopago.com";
    /// <summary>URL publica do webhook, ex.: https://loja.com.br/api/webhooks/mercadopago.</summary>
    public string NotificationUrl { get; set; } = "";
}

/// <summary>
/// Mercado Pago via Payments API (Pix e cartao com token do Bricks).
/// Endpoints/campos conforme a documentacao publica do MP; validar em sandbox antes de producao.
/// </summary>
public class MercadoPagoGateway(HttpClient http, IOptions<MercadoPagoOptions> options) : IPaymentGateway
{
    private readonly MercadoPagoOptions _o = options.Value;
    private static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public async Task<PagamentoResultado> CriarPagamentoAsync(PagamentoRequest r, CancellationToken ct = default)
    {
        var nomes = r.Nome.Trim().Split(' ', 2);
        var payer = new
        {
            email = r.Email, first_name = nomes[0], last_name = nomes.Length > 1 ? nomes[1] : nomes[0],
            identification = new { type = "CPF", number = r.Documento },
        };
        object corpo = r.Pix
            ? new
            {
                transaction_amount = r.Valor, description = r.Descricao, payment_method_id = "pix", payer,
                external_reference = r.Referencia, notification_url = r.NotificationUrl ?? Nz(_o.NotificationUrl),
                date_of_expiration = r.ExpiraEm.ToString("yyyy-MM-dd'T'HH:mm:ss.fffzzz"),
            }
            : new
            {
                transaction_amount = r.Valor, description = r.Descricao, token = r.CartaoToken, installments = r.Parcelas,
                payment_method_id = r.MetodoId, issuer_id = r.EmissorId, payer,
                external_reference = r.Referencia, notification_url = r.NotificationUrl ?? Nz(_o.NotificationUrl),
            };
        using var req = Montar(HttpMethod.Post, "/v1/payments", corpo);
        req.Headers.Add("X-Idempotency-Key", $"pay-{r.Referencia}");     // mesma tentativa nunca cobra duas vezes
        using var resp = await http.SendAsync(req, ct);
        var p = await Ler(resp, ct);
        var td = p.PointOfInteraction?.TransactionData;
        return new PagamentoResultado(p.Id.ToString(), Mapear(p.Status), td?.QrCode, td?.QrCodeBase64, p.DateOfExpiration, p.StatusDetail);
    }

    public async Task<PagamentoInfo> ObterPagamentoAsync(string id, CancellationToken ct = default)
    {
        using var req = Montar(HttpMethod.Get, $"/v1/payments/{Uri.EscapeDataString(id)}", null);
        using var resp = await http.SendAsync(req, ct);
        var p = await Ler(resp, ct);
        var taxa = p.FeeDetails?.Sum(f => f.Amount);
        return new PagamentoInfo(p.Id.ToString(), Mapear(p.Status), p.ExternalReference, p.TransactionAmount, taxa, p.TransactionDetails?.NetReceivedAmount, p.StatusDetail);
    }

    public async Task ReembolsarAsync(string id, CancellationToken ct = default)
    {
        using var req = Montar(HttpMethod.Post, $"/v1/payments/{Uri.EscapeDataString(id)}/refunds", new { });
        req.Headers.Add("X-Idempotency-Key", $"refund-{id}");
        using var resp = await http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) throw new PagamentoException($"Reembolso falhou (HTTP {(int)resp.StatusCode}).");
    }

    public static StatusPagamento Mapear(string? s) => s switch
    {
        "approved" => StatusPagamento.Aprovado,
        "rejected" => StatusPagamento.Rejeitado,
        "cancelled" or "expired" => StatusPagamento.Cancelado,
        "refunded" or "charged_back" => StatusPagamento.Reembolsado,
        _ => StatusPagamento.Pendente,   // pending, in_process, authorized...
    };

    /// <summary>
    /// Valida o header x-signature do webhook: manifest "id:{data.id};request-id:{x-request-id};ts:{ts};" com HMAC-SHA256.
    /// </summary>
    public static bool AssinaturaValida(string? xSignature, string? xRequestId, string? dataId, string segredo)
    {
        if (string.IsNullOrEmpty(xSignature) || string.IsNullOrEmpty(segredo)) return false;
        string? ts = null, v1 = null;
        foreach (var parte in xSignature.Split(','))
        {
            var kv = parte.Split('=', 2);
            if (kv.Length != 2) continue;
            if (kv[0].Trim() == "ts") ts = kv[1].Trim(); else if (kv[0].Trim() == "v1") v1 = kv[1].Trim();
        }
        if (ts is null || v1 is null) return false;
        var manifest = $"id:{(dataId ?? "").ToLowerInvariant()};request-id:{xRequestId};ts:{ts};";
        var hash = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(segredo), Encoding.UTF8.GetBytes(manifest))).ToLowerInvariant();
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(hash), Encoding.UTF8.GetBytes(v1.ToLowerInvariant()));
    }

    private static string? Nz(string s) => string.IsNullOrWhiteSpace(s) ? null : s;

    private HttpRequestMessage Montar(HttpMethod m, string caminho, object? corpo)
    {
        if (string.IsNullOrWhiteSpace(_o.AccessToken)) throw new PagamentoException("Mercado Pago nao configurado (MercadoPago:AccessToken).");
        var req = new HttpRequestMessage(m, _o.ApiBase.TrimEnd('/') + caminho);
        req.Headers.Authorization = new("Bearer", _o.AccessToken);
        if (corpo is not null) req.Content = new StringContent(JsonSerializer.Serialize(corpo, Json), Encoding.UTF8, "application/json");
        return req;
    }

    private static async Task<MpPagamento> Ler(HttpResponseMessage resp, CancellationToken ct)
    {
        if (!resp.IsSuccessStatusCode)
        {
            var txt = await resp.Content.ReadAsStringAsync(ct);
            throw new PagamentoException($"Mercado Pago recusou a requisicao (HTTP {(int)resp.StatusCode}): {(txt.Length > 300 ? txt[..300] : txt)}");
        }
        return await resp.Content.ReadFromJsonAsync<MpPagamento>(ct) ?? throw new PagamentoException("Resposta vazia do Mercado Pago.");
    }

    private class MpPagamento
    {
        [JsonPropertyName("id")] public long Id { get; set; }
        [JsonPropertyName("status")] public string? Status { get; set; }
        [JsonPropertyName("status_detail")] public string? StatusDetail { get; set; }
        [JsonPropertyName("external_reference")] public string? ExternalReference { get; set; }
        [JsonPropertyName("transaction_amount")] public decimal TransactionAmount { get; set; }
        [JsonPropertyName("date_of_expiration")] public DateTimeOffset? DateOfExpiration { get; set; }
        [JsonPropertyName("point_of_interaction")] public MpPoi? PointOfInteraction { get; set; }
        [JsonPropertyName("fee_details")] public List<MpFee>? FeeDetails { get; set; }
        [JsonPropertyName("transaction_details")] public MpTd? TransactionDetails { get; set; }
    }
    private class MpPoi { [JsonPropertyName("transaction_data")] public MpTx? TransactionData { get; set; } }
    private class MpTx
    {
        [JsonPropertyName("qr_code")] public string? QrCode { get; set; }
        [JsonPropertyName("qr_code_base64")] public string? QrCodeBase64 { get; set; }
    }
    private class MpFee { [JsonPropertyName("amount")] public decimal Amount { get; set; } }
    private class MpTd { [JsonPropertyName("net_received_amount")] public decimal? NetReceivedAmount { get; set; } }
}

/// <summary>Gateway de desenvolvimento/testes (sem credenciais). Aprova manualmente via Aprovar().</summary>
public class FakePaymentGateway : IPaymentGateway
{
    private readonly Dictionary<string, (PagamentoRequest req, StatusPagamento status)> _p = [];
    private int _seq = 1000;
    public bool Falhar { get; set; }
    public List<string> Reembolsados { get; } = [];

    public Task<PagamentoResultado> CriarPagamentoAsync(PagamentoRequest r, CancellationToken ct = default)
    {
        if (Falhar) throw new PagamentoException("Gateway indisponivel");
        var id = (++_seq).ToString();
        var st = !r.Pix && r.CartaoToken == "tok_aprovado" ? StatusPagamento.Aprovado : !r.Pix && r.CartaoToken == "tok_recusado" ? StatusPagamento.Rejeitado : StatusPagamento.Pendente;
        lock (_p) _p[id] = (r, st);
        return Task.FromResult(new PagamentoResultado(id, st, r.Pix ? $"00020126FAKEPIX{id}" : null, null, r.Pix ? r.ExpiraEm : null, null));
    }

    public void Definir(string id, StatusPagamento st) { lock (_p) _p[id] = (_p[id].req, st); }
    public string? IdPorReferencia(string referencia) { lock (_p) return _p.FirstOrDefault(x => x.Value.req.Referencia == referencia).Key; }

    public Task<PagamentoInfo> ObterPagamentoAsync(string id, CancellationToken ct = default)
    {
        (PagamentoRequest req, StatusPagamento status) x;
        lock (_p) { if (!_p.TryGetValue(id, out x)) throw new PagamentoException("Pagamento nao encontrado."); }
        return Task.FromResult(new PagamentoInfo(id, x.status, x.req.Referencia, x.req.Valor, Math.Round(x.req.Valor * 0.0099m, 2), Math.Round(x.req.Valor * 0.9901m, 2), null));
    }

    public Task ReembolsarAsync(string id, CancellationToken ct = default)
    {
        Reembolsados.Add(id); Definir(id, StatusPagamento.Reembolsado); return Task.CompletedTask;
    }
}

/// <summary>Usado quando nao ha credenciais: recusa tudo (falha fechada) em vez de aprovar pagamentos.</summary>
public class GatewayNaoConfigurado : IPaymentGateway
{
    private static PagamentoException Erro() => new("Pagamentos nao configurados (defina MercadoPago:AccessToken).");
    public Task<PagamentoResultado> CriarPagamentoAsync(PagamentoRequest r, CancellationToken ct = default) => throw Erro();
    public Task<PagamentoInfo> ObterPagamentoAsync(string id, CancellationToken ct = default) => throw Erro();
    public Task ReembolsarAsync(string id, CancellationToken ct = default) => throw Erro();
}
