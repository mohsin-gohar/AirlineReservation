using AirlineReservation.Data;
using AirlineReservation.Models;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Services;

/// <summary>
/// Idempotent reconciliation helper for external payment operations whose provider and ledger
/// phases did not both complete. It never re-issues a charge/refund: it only inspects the
/// durable ledger and updates operation state. Operations that cannot be resolved automatically
/// (no matching ledger row and no provider status API) remain RequiresReconciliation for manual review.
/// </summary>
public sealed class PaymentReconciliationService(ApplicationDbContext db)
{
    public async Task<bool> ReconcileAsync(string operationKey, CancellationToken ct = default)
    {
        var op = await db.PaymentOperations.FirstOrDefaultAsync(x => x.OperationKey == operationKey, ct);
        if (op is null) return false;
        if (op.Status == PaymentOperationStatus.Reconciled) return true;
        if (op.Status == PaymentOperationStatus.LedgerRecorded)
        {
            op.Status = PaymentOperationStatus.Reconciled;
            op.ReconciledAt = DateTime.UtcNow;
            op.UpdatedAt = DateTime.UtcNow;
            op.ReconciliationNote = "Ledger row present; operation reconciled.";
            await db.SaveChangesAsync(ct);
            return true;
        }
        // RequiresReconciliation or ProviderSucceeded: look for a matching completed ledger row.
        var hasLedger = await db.Payments.AnyAsync(x => x.IdempotencyKey == operationKey && x.Status == PaymentStatus.Completed, ct);
        if (hasLedger)
        {
            op.Status = PaymentOperationStatus.Reconciled;
            op.ReconciledAt = DateTime.UtcNow;
            op.UpdatedAt = DateTime.UtcNow;
            op.ReconciliationNote = "Matching completed ledger row found; operation reconciled.";
            await db.SaveChangesAsync(ct);
            return true;
        }
        // Cannot resolve without a provider status API or a ledger row: leave for manual review.
        if (op.Status != PaymentOperationStatus.RequiresReconciliation)
        {
            op.Status = PaymentOperationStatus.RequiresReconciliation;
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
