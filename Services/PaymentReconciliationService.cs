using AirlineReservation.Data;
using AirlineReservation.Models;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Services;

/// <summary>
/// Idempotent reconciliation helper for external payment operations whose provider and ledger
/// phases did not both complete. It never re-issues a charge/refund: it only inspects the
/// durable ledger and updates operation state.
///
/// A ledger row is accepted as the authoritative outcome of an operation only when it matches
/// the operation on ALL of: idempotency key, BookingId, Amount and TransactionType, and is
/// Completed. Zero matches leaves the operation in manual review; more than one match is
/// ambiguous and is never auto-reconciled.
/// </summary>
public sealed class PaymentReconciliationService(ApplicationDbContext db)
{
    public async Task<bool> ReconcileAsync(string operationKey, CancellationToken ct = default)
    {
        var op = await db.PaymentOperations.FirstOrDefaultAsync(x => x.OperationKey == operationKey, ct);
        if (op is null) return false;
        if (op.Status == PaymentOperationStatus.Reconciled) return true;

        // Verify the authoritative ledger outcome for this exact operation.
        var matches = await db.Payments
            .Where(x => x.IdempotencyKey == operationKey
                     && x.BookingId == op.BookingId
                     && x.Amount == op.Amount
                     && x.TransactionType == op.TransactionType
                     && x.Status == PaymentStatus.Completed)
            .ToListAsync(ct);

        if (matches.Count == 1)
        {
            op.Status = PaymentOperationStatus.Reconciled;
            op.ReconciledAt = DateTime.UtcNow;
            op.UpdatedAt = DateTime.UtcNow;
            op.ReconciliationNote = "Exactly one matching completed ledger row verified (key, booking, amount, type).";
            await db.SaveChangesAsync(ct);
            return true;
        }

        if (matches.Count > 1)
        {
            // Ambiguous: never auto-resolve. Keep for manual review.
            if (op.Status != PaymentOperationStatus.RequiresReconciliation)
            {
                op.Status = PaymentOperationStatus.RequiresReconciliation;
                op.FailureReason = "Multiple matching completed ledger rows found; ambiguous, manual review required.";
                op.UpdatedAt = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);
            }
            return false;
        }

        // No authoritative ledger row: cannot resolve without provider status evidence.
        if (op.Status != PaymentOperationStatus.RequiresReconciliation)
        {
            op.Status = PaymentOperationStatus.RequiresReconciliation;
            op.FailureReason ??= "No matching completed ledger row; reconciliation requires provider evidence.";
            op.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
        }
        return false;
    }

    public async Task<IReadOnlyList<PaymentOperation>> ListPendingReconciliationAsync(CancellationToken ct = default)
        => await db.PaymentOperations
            .Where(x => x.Status == PaymentOperationStatus.RequiresReconciliation || x.Status == PaymentOperationStatus.ProviderSucceeded)
            .OrderBy(x => x.CreatedAt)
            .ToListAsync(ct);
}