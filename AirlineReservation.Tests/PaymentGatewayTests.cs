using AirlineReservation.Models;
using AirlineReservation.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace AirlineReservation.Tests;

public class PaymentGatewayTests
{
    private readonly SandboxPaymentGateway _gateway = new(NullLogger<SandboxPaymentGateway>.Instance);

    private static PaymentRequest Request(decimal amount, string key, PaymentTransactionType type = PaymentTransactionType.Charge)
        => new(amount, key, "****1234", type);

    [Fact]
    public async Task ChargeAsync_ReturnsSuccessWithGatewayReference()
    {
        var result = await _gateway.ChargeAsync(Request(250m, "buy-test-1"));

        Assert.True(result.Success);
        Assert.False(string.IsNullOrWhiteSpace(result.GatewayTransactionId));
        Assert.StartsWith("CHG-", result.GatewayTransactionId!);
        Assert.Null(result.FailureReason);
    }

    [Fact]
    public async Task ChargeAsync_ReusesOriginalResultForSameIdempotencyKey()
    {
        var first = await _gateway.ChargeAsync(Request(250m, "buy-test-idem"));
        var retry = await _gateway.ChargeAsync(Request(250m, "buy-test-idem"));

        Assert.Equal(first.GatewayTransactionId, retry.GatewayTransactionId);
    }

    [Fact]
    public async Task RefundAsync_IsIdempotentForSameKey()
    {
        var first = await _gateway.RefundAsync(Request(125m, "refund-test-idem", PaymentTransactionType.Refund));
        var retry = await _gateway.RefundAsync(Request(125m, "refund-test-idem", PaymentTransactionType.Refund));

        Assert.True(first.Success);
        Assert.Equal(first.GatewayTransactionId, retry.GatewayTransactionId);
    }

    [Fact]
    public async Task Gateway_RejectsNonPositiveAmounts()
    {
        var result = await _gateway.ChargeAsync(Request(0m, "buy-invalid"));

        Assert.False(result.Success);
        Assert.Null(result.GatewayTransactionId);
        Assert.Contains("greater than zero", result.FailureReason, StringComparison.OrdinalIgnoreCase);
    }
}
