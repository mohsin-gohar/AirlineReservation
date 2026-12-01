using AirlineReservation.Models;

namespace AirlineReservation.Services;

/// <summary>Request sent to the payment gateway. IdempotencyKey guarantees a retry cannot create a second financial transaction.</summary>
public sealed record PaymentRequest(
    decimal Amount,
    string IdempotencyKey,
    string CardNumberMasked,
    PaymentTransactionType TransactionType);

/// <summary>Gateway result. GatewayTransactionId is the authoritative reference stored in the audit trail.</summary>
public sealed record PaymentResult(bool Success, string? GatewayTransactionId, string? FailureReason);

/// <summary>Payment gateway abstraction so booking logic never depends on a specific provider or card processor.</summary>
public interface IPaymentGateway
{
    Task<PaymentResult> ChargeAsync(PaymentRequest request, CancellationToken ct = default);
    Task<PaymentResult> RefundAsync(PaymentRequest request, CancellationToken ct = default);
}
