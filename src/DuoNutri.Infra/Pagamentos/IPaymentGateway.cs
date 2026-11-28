namespace DuoNutri.Infra.Pagamentos;

public enum StatusPagamento { Pendente, Aprovado, Rejeitado, Cancelado, Reembolsado }

public record PagamentoRequest(string Referencia, decimal Valor, string Descricao, string Email, string Nome, string Documento,
    bool Pix, string? CartaoToken, int Parcelas, string? MetodoId, string? EmissorId, DateTimeOffset ExpiraEm, string? NotificationUrl);

public record PagamentoResultado(string Id, StatusPagamento Status, string? PixCopiaECola, string? PixQrCodeBase64, DateTimeOffset? PixExpiraEm, string? Detalhe);

/// <summary>Estado autoritativo de um pagamento, consultado direto no gateway (nunca confiar no corpo do webhook).</summary>
public record PagamentoInfo(string Id, StatusPagamento Status, string? Referencia, decimal Valor, decimal? Taxa, decimal? Liquido, string? Detalhe);

public interface IPaymentGateway
{
    Task<PagamentoResultado> CriarPagamentoAsync(PagamentoRequest r, CancellationToken ct = default);
    Task<PagamentoInfo> ObterPagamentoAsync(string id, CancellationToken ct = default);
    Task ReembolsarAsync(string id, CancellationToken ct = default);
}

public class PagamentoException(string message) : Exception(message);
