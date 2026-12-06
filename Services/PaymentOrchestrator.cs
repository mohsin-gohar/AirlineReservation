using AirlineReservation.Data;
using AirlineReservation.Models;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Services;

public enum PaymentOrchestrationOutcome
{
    /// <summary>Provider succeeded and the local ledger/booking commit was saved.</summary>
    Succeeded,
    /// <summary>The operation key was already completed; nothing was charged again.</summary>
    AlreadyCompleted,
    /// <summary>The provider declined (or a previous attempt was declined); no local changes.</summary>
    Declined,
    /// <summary>Provider result is unknown or the local commit failed after provider success. Manual reconciliation required.</summary>
    Unknown,
    /// <summary>The idempotency key was reused with a different booking, amount or transaction type.</summary>
    Conflict
}

public sealed record PaymentOrchestrationResult(
    PaymentOrchestrationOutcome Outcome,
    string? ProviderTransactionId = null,
    string? FailureReason = null,
    string? OperationKey = null)
{
    public bool Success => Outcome is PaymentOrchestrationOutcome.Succeeded or PaymentOrchestrationOutcome.AlreadyCompleted;
    public bool NeedsReconciliation => Outcome == PaymentOrchestrationOutcome.Unknown;
}

public sealed record PaymentIntent(
    int BookingId,
    decimal Amount,
    PaymentTransactionType TransactionType,
    string OperationKey,
    string CardMask = "****");

/// <summary>
/// Central payment/refund orchestration. Guarantees:
/// <list type="bullet">
/// <item>A durable <see cref="PaymentOperation"/> is persisted and committed BEFORE the external provider is called.</item>
/// <item>No database transaction is held open while waiting for the provider.</item>
/// <item>The local ledger + booking changes run afterwards in one transaction and are committed together with the operation status.</item>
/// <item>Reusing a key with a different booking/amount/type is rejected; a retried key never re-charges.</item>
/// <item>Timeouts, thrown provider errors and post-success local failures become <c>RequiresReconciliation</c>, never assumed success/failure.</item>
/// </list>
/// </summary>
public sealed class PaymentOrchestrator(
    ApplicationDbContext db,
    IPaymentGateway gateway,
    ILogger<PaymentOrchestrator> logger)
{
    public async Task<PaymentOrchestrationResult> ExecuteAsync(
        PaymentIntent intent,
        Func<PaymentOperation, Task> commitLocalChanges,
        CancellationToken ct = default)
    {
        var correlationId = Guid.NewGuid().ToString("N");
        var op = await db.PaymentOperations.FirstOrDefaultAsync(x => x.OperationKey == intent.OperationKey, ct);
        if (op is not null)
            return await ClassifyExistingAsync(op, intent, ct);

        op = new PaymentOperation
        {
            OperationKey = intent.OperationKey,
            CorrelationId = correlationId,
            BookingId = intent.BookingId,
            Amount = intent.Amount,
            TransactionType = intent.TransactionType,
            Status = PaymentOperationStatus.Pending,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        db.PaymentOperations.Add(op);
        try
        {
            // Durable intent: committed before any external call.
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Concurrent request inserted the same key first; re-read and classify (never charge twice).
            db.ChangeTracker.Clear();
            var existing = await db.PaymentOperations.FirstOrDefaultAsync(x => x.OperationKey == intent.OperationKey, ct);
            if (existing is null) throw;
            return await ClassifyExistingAsync(existing, intent, ct);
        }

        // ---- External provider call: deliberately OUTSIDE any database transaction ----
        PaymentResult result;
        try
        {
            result = intent.TransactionType == PaymentTransactionType.Charge
                ? await gateway.ChargeAsync(new PaymentRequest(intent.Amount, intent.OperationKey, intent.CardMask, PaymentTransactionType.Charge), ct)
                : await gateway.RefundAsync(new PaymentRequest(intent.Amount, intent.OperationKey, intent.CardMask, PaymentTransactionType.Refund), ct);
        }
        catch (Exception ex)
        {
            // Timeout / transport failure: the provider may or may not have processed it.
            await MarkReconciliationAsync(intent.OperationKey,
                $"Provider result unknown after {ex.GetType().Name}; manual reconciliation required.", ct);
            return new(PaymentOrchestrationOutcome.Unknown, FailureReason: "Provider result is unknown; the operation requires reconciliation.", OperationKey: intent.OperationKey);
        }

        if (!result.Success)
        {
            op.Status = PaymentOperationStatus.Failed;
            op.FailureReason = Truncate(result.FailureReason ?? "Provider declined the operation.");
            op.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            return new(PaymentOrchestrationOutcome.Declined, FailureReason: op.FailureReason, OperationKey: intent.OperationKey);
        }

        op.ProviderTransactionId = result.GatewayTransactionId;
        op.Status = PaymentOperationStatus.ProviderSucceeded;
        op.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        // ---- Local ledger + booking changes: one transaction AFTER the provider result ----
        await using var tx = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
        try
        {
            await commitLocalChanges(op);
            op.Status = PaymentOperationStatus.LedgerRecorded;
            op.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            if (tx is not null) await tx.CommitAsync(ct);
            logger.LogInformation("Payment operation {OperationKey} ({Type}) completed. Correlation {CorrelationId}.",
                intent.OperationKey, intent.TransactionType, correlationId);
            return new(PaymentOrchestrationOutcome.Succeeded, op.ProviderTransactionId, OperationKey: intent.OperationKey);
        }
        catch (Exception ex)
        {
            if (tx is not null) await tx.RollbackAsync(ct);
            // Discard in-memory changes from the failed commit; the durable operation history remains.
            db.ChangeTracker.Clear();
            // A concurrent request may have recorded the identical ledger row first (unique key).
            // Only an exact match (key, booking, amount, type) counts as the same operation.
            var recorded = await db.Payments.AsNoTracking().FirstOrDefaultAsync(x =>
                x.IdempotencyKey == intent.OperationKey && x.BookingId == intent.BookingId
                && x.Amount == intent.Amount && x.TransactionType == intent.TransactionType
                && x.Status == PaymentStatus.Completed, ct);
            if (recorded is not null)
            {
                await MarkReconciledAsync(intent.OperationKey, "Concurrent request recorded the matching ledger row.", ct);
                return new(PaymentOrchestrationOutcome.AlreadyCompleted, recorded.GatewayTransactionId, OperationKey: intent.OperationKey);
            }
            await MarkReconciliationAsync(intent.OperationKey,
                $"Provider succeeded but local commit failed ({ex.GetType().Name}); manual reconciliation required.", ct);
            logger.LogError(ex, "Payment {OperationKey} succeeded at the provider but the local commit failed. Correlation {CorrelationId}.",
                intent.OperationKey, correlationId);
            return new(PaymentOrchestrationOutcome.Unknown, op.ProviderTransactionId,
                "Payment succeeded at the provider but could not be recorded; it requires reconciliation.", intent.OperationKey);
        }
    }

    private async Task<PaymentOrchestrationResult> ClassifyExistingAsync(PaymentOperation op, PaymentIntent intent, CancellationToken ct)
    {
        if (op.BookingId != intent.BookingId || op.Amount != intent.Amount || op.TransactionType != intent.TransactionType)
        {
            logger.LogWarning("Idempotency key {OperationKey} was reused with different booking/amount/type.", intent.OperationKey);
            return new(PaymentOrchestrationOutcome.Conflict, FailureReason: "This idempotency key was already used for a different booking, amount or transaction type.", OperationKey: intent.OperationKey);
        }

        switch (op.Status)
        {
            case PaymentOperationStatus.LedgerRecorded:
            case PaymentOperationStatus.Reconciled:
                return new(PaymentOrchestrationOutcome.AlreadyCompleted, op.ProviderTransactionId, OperationKey: intent.OperationKey);
            case PaymentOperationStatus.Failed:
                return new(PaymentOrchestrationOutcome.Declined, FailureReason: op.FailureReason, OperationKey: intent.OperationKey);
            default:
                // Pending / ProviderSucceeded / RequiresReconciliation: a previous attempt may have
                // reached the provider. Never re-issue the charge; escalate for manual review.
                if (op.Status != PaymentOperationStatus.RequiresReconciliation)
                {
                    op.Status = PaymentOperationStatus.RequiresReconciliation;
                    op.FailureReason ??= "Operation was retried after an incomplete attempt; manual reconciliation required.";
                    op.UpdatedAt = DateTime.UtcNow;
                    await db.SaveChangesAsync(ct);
                }
                return new(PaymentOrchestrationOutcome.Unknown, op.ProviderTransactionId,
                    "A previous attempt for this key is incomplete; manual reconciliation is required.", intent.OperationKey);
        }
    }

    private async Task MarkReconciledAsync(string operationKey, string note, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var op = await db.PaymentOperations.FirstOrDefaultAsync(x => x.OperationKey == operationKey, ct);
        if (op is null) return;
        op.Status = PaymentOperationStatus.Reconciled;
        op.ReconciliationNote = note;
        op.ReconciledAt = DateTime.UtcNow;
        op.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    private async Task MarkReconciliationAsync(string operationKey, string reason, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var op = await db.PaymentOperations.FirstOrDefaultAsync(x => x.OperationKey == operationKey, ct);
        if (op is null) return;
        op.Status = PaymentOperationStatus.RequiresReconciliation;
        op.FailureReason = Truncate(reason);
        op.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    private static string Truncate(string value) => value.Length <= 500 ? value : value[..500];
}
