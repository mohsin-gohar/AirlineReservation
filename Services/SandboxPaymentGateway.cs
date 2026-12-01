using System.Collections.Concurrent;
using AirlineReservation.Models;

namespace AirlineReservation.Services;

/// <summary>
/// Deterministic in-process gateway for local/development use. Real deployments can replace this
/// registration with a provider-backed implementation without changing any booking code.
/// Idempotency is enforced both here (process level) and by the unique DB index (durable level).
/// </summary>
public sealed class SandboxPaymentGateway(ILogger<SandboxPaymentGateway> logger) : IPaymentGateway
{
    private static readonly ConcurrentDictionary<string, PaymentResult> Processed = new();

    public Task<PaymentResult> ChargeAsync(PaymentRequest request, CancellationToken ct = default)
        => ProcessAsync("CHG", request, ct);

    public Task<PaymentResult> RefundAsync(PaymentRequest request, CancellationToken ct = default)
        => ProcessAsync("REF", request, ct);

    private Task<PaymentResult> ProcessAsync(string prefix, PaymentRequest request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (request.Amount <= 0m)
            return Task.FromResult(new PaymentResult(false, null, "Payment amount must be greater than zero."));
        if (string.IsNullOrWhiteSpace(request.IdempotencyKey))
            return Task.FromResult(new PaymentResult(false, null, "A payment idempotency key is required."));

        var key = $"{prefix}:{request.IdempotencyKey}";
        if (Processed.TryGetValue(key, out var existing))
        {
            logger.LogInformation("Payment idempotency hit for {Key}; returning original gateway result.", key);
            return Task.FromResult(existing);
        }

        var result = new PaymentResult(true, $"{prefix}-{Guid.NewGuid():N}", null);
        Processed.TryAdd(key, result);
        return Task.FromResult(result);
    }
}
