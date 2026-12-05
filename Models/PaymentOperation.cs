namespace AirlineReservation.Models;

/// <summary>
/// Durable state of an external payment operation. External provider calls and the local SQL
/// ledger are NOT one atomic transaction; this record tracks the two phases independently so an
/// incomplete operation (provider succeeded but ledger failed, or vice-versa) can be detected
/// and reconciled rather than silently lost or duplicated.
/// </summary>
public enum PaymentOperationStatus
{
    Pending = 0,
    ProviderSucceeded = 1,
    LedgerRecorded = 2,
    Failed = 3,
    RequiresReconciliation = 4,
    Reconciled = 5
}

public class PaymentOperation
{
    public int PaymentOperationId { get; set; }
    public string OperationKey { get; set; } = string.Empty;
    public string CorrelationId { get; set; } = string.Empty;
    public int BookingId { get; set; }
    public PaymentTransactionType TransactionType { get; set; }
    public decimal Amount { get; set; }
    public PaymentOperationStatus Status { get; set; } = PaymentOperationStatus.Pending;
    public string? ProviderTransactionId { get; set; }
    public string? FailureReason { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReconciledAt { get; set; }
    public string? ReconciliationNote { get; set; }
}
