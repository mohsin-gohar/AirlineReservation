namespace AirlineReservation.Models;

/// <summary>
/// Discriminator for lifecycle operations (cancellations and reinstatements).
/// </summary>
public enum LifecycleOperationType { Cancellation, Reinstatement }

/// <summary>
/// Durable lifecycle operation identity. Every cancellation receives a unique operation key
/// (e.g. "cancel:5:1"); a reinstatement references the exact cancellation it reverses
/// (ReversesOperationId) and derives its own key from the cancellation key
/// (e.g. "reinstate:cancel:5:1"). Repeating the same operation is idempotent; a new
/// cancellation after a reinstatement gets a new operation key. The exact SkyMiles
/// reversed by a cancellation is recorded here so reinstatement restores exactly that
/// deduction and never re-awards miles that were never reversed.
/// </summary>
public class LifecycleOperation
{
    public int LifecycleOperationId { get; set; }
    public string OperationKey { get; set; } = string.Empty;
    public LifecycleOperationType OperationType { get; set; }
    public int? BookingId { get; set; }
    public int? ReversesOperationId { get; set; }
    public int MilesReversed { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public LifecycleOperation? ReversesOperation { get; set; }
}
