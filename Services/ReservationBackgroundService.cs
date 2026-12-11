using AirlineReservation.Data;
using AirlineReservation.Models;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Services;

/// <summary>
/// Durable, multi-instance-safe background processing for hold expiry and notification delivery.
///
/// Concurrency model: every unit of work is CLAIMED with a single atomic conditional UPDATE
/// (ExecuteUpdateAsync). Only the instance whose UPDATE affects exactly one row owns the work,
/// so two application instances can never release the same seats twice or deliver the same
/// notification concurrently. A process-local semaphore is used only as a cheap in-process
/// fast path; correctness comes from the database claim.
///
/// Delivery guarantee: notifications are at-least-once with a lease. If a worker crashes after
/// claiming but before completing, the lease expires and another worker retries — so a duplicate
/// is possible in that narrow window, which is documented rather than hidden.
/// </summary>
public sealed class ReservationBackgroundService(
    IServiceScopeFactory scopeFactory,
    ILogger<ReservationBackgroundService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);
    // Lease: how long a claimed notification is reserved before another worker may retry it.
    private static readonly TimeSpan NotificationLease = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessHoldExpiryAsync(stoppingToken);
                await ProcessNotificationsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogError(ex, "Background processing failed; will retry on the next interval.");
            }
            try { await Task.Delay(Interval, stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }

    /// <summary>
    /// Expires holds whose 48-hour window elapsed, releasing seats exactly once per booking.
    /// Each row is CLAIMED with an atomic conditional UPDATE on HoldReleasedAt, so concurrent
    /// instances cannot double-release inventory. Confirmed bookings are never touched.
    /// </summary>
    private async Task ProcessHoldExpiryAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var now = DateTime.UtcNow;

        var candidates = await db.Bookings
            .Where(b => b.BookingType == BookingType.Blocked
                     && b.BookingStatus == BookingStatus.Active
                     && b.HoldReleasedAt == null
                     && b.CreatedAt.AddHours(48) < now)
            .OrderBy(b => b.BookingId)
            .Select(b => b.BookingId)
            .Take(200)
            .ToListAsync(ct);

        var released = 0; var skipped = 0; var failed = 0;
        foreach (var id in candidates)
        {
            try
            {
                if (await ReleaseHoldAsync(db, id, now, ct)) released++;
                else skipped++;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                failed++;
                // The claim is rolled back with the failed transaction, so the hold is retried next pass.
                logger.LogError(ex, "Hold expiry failed for booking {BookingId}; it will be retried on the next pass.", id);
            }
        }
        if (released + skipped + failed > 0)
            logger.LogInformation("Hold expiry pass: {Released} released, {Skipped} skipped, {Failed} failed.", released, skipped, failed);
    }

    /// <summary>
    /// Releases one expired hold. On a relational provider the claim (HoldReleasedAt) and the
    /// inventory release are committed in ONE transaction: a crash or failure before commit rolls
    /// both back, so the hold is retried instead of being left claimed-but-unreleased. The
    /// conditional UPDATE decides ownership across instances, and Flight.RowVersion protects the
    /// seat counter. The InMemory provider has no transactions and is used for LOGIC tests only.
    /// </summary>
    private static async Task<bool> ReleaseHoldAsync(ApplicationDbContext db, int id, DateTime now, CancellationToken ct)
    {
        // Per-booking reference; never reuse one number across several bookings.
        var cancellationNumber = await NewCancellationNumberAsync(db, ct);

        if (db.Database.IsRelational())
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var claimed = await db.Bookings
                .Where(b => b.BookingId == id && b.HoldReleasedAt == null
                         && b.BookingStatus == BookingStatus.Active
                         && b.BookingType == BookingType.Blocked
                         && b.CreatedAt.AddHours(48) < now)
                .ExecuteUpdateAsync(s => s.SetProperty(b => b.HoldReleasedAt, now)
                                          .SetProperty(b => b.BookingStatus, BookingStatus.Cancelled)
                                          .SetProperty(b => b.CancellationNumber, cancellationNumber)
                                          .SetProperty(b => b.UpdatedAt, now), ct);
            if (claimed != 1) { await tx.RollbackAsync(ct); return false; }

            var booking = await db.Bookings.AsNoTracking().Include(b => b.Flight).SingleAsync(b => b.BookingId == id, ct);
            if (booking.Flight is null) { await tx.RollbackAsync(ct); return false; }
            // Release both the cabin counter and every concrete seat held by this booking.
            var relationalAssignments = await db.SeatAssignments
                .Where(s => s.Passenger.BookingId == id)
                .ToListAsync(ct);
            db.SeatAssignments.RemoveRange(relationalAssignments);
            var flight = await db.Flights.SingleAsync(f => f.FlightId == booking.FlightId, ct);
            FareCalculator.AdjustSeats(flight, booking.SeatClassId, booking.PassengerCount);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return true;
        }

        // InMemory: single-threaded logic equivalent (no transaction support).
        var held = await db.Bookings.Include(b => b.Flight).SingleOrDefaultAsync(b => b.BookingId == id
            && b.HoldReleasedAt == null && b.BookingStatus == BookingStatus.Active
            && b.BookingType == BookingType.Blocked && b.CreatedAt.AddHours(48) < now, ct);
        if (held?.Flight is null) return false;
        held.HoldReleasedAt = now;
        held.BookingStatus = BookingStatus.Cancelled;
        held.CancellationNumber = cancellationNumber;
        held.UpdatedAt = now;
        var inMemoryAssignments = await db.SeatAssignments
            .Where(s => s.Passenger.BookingId == id)
            .ToListAsync(ct);
        db.SeatAssignments.RemoveRange(inMemoryAssignments);
        FareCalculator.AdjustSeats(held.Flight, held.SeatClassId, held.PassengerCount);
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>
    /// Atomically leases a due notification. Relational providers use a single conditional UPDATE;
    /// the InMemory test provider uses a single-threaded equivalent (logic verification only).
    /// </summary>
    private static async Task<bool> ClaimNotificationAsync(ApplicationDbContext db, int id, DateTime now, DateTime leaseEnd, CancellationToken ct)
    {
        if (db.Database.IsRelational())
        {
            var claimed = await db.Notifications
                .Where(n => n.NotificationId == id && !n.Sent
                         && (n.NextRetryAt == null || n.NextRetryAt <= now))
                .ExecuteUpdateAsync(s => s.SetProperty(n => n.NextRetryAt, leaseEnd), ct);
            return claimed == 1;
        }

        var n = await db.Notifications.SingleOrDefaultAsync(x => x.NotificationId == id && !x.Sent
            && (x.NextRetryAt == null || x.NextRetryAt <= now), ct);
        if (n is null) return false;
        n.NextRetryAt = leaseEnd;
        await db.SaveChangesAsync(ct);
        return true;
    }

    // Test hooks: allow deterministic single-pass invocation with two racing instances.
    public Task ProcessHoldExpiryForTestAsync(CancellationToken ct) => ProcessHoldExpiryAsync(ct);
    public Task ProcessNotificationsForTestAsync(CancellationToken ct) => ProcessNotificationsAsync(ct);

    private static async Task<string> NewCancellationNumberAsync(ApplicationDbContext db, CancellationToken ct)
    {
        var raw = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var n = $"CX-{raw}";
        while (await db.Bookings.AnyAsync(b => b.CancellationNumber == n, ct)) n = $"CX-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
        return n;
    }

    /// <summary>
    /// Delivers due notifications, claiming each one with an atomic lease update so only one
    /// instance sends it. Attempts and retry times are persisted for audit and backoff.
    /// </summary>
    private async Task ProcessNotificationsAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var delivery = scope.ServiceProvider.GetRequiredService<INotificationDelivery>();
        var now = DateTime.UtcNow;

        var due = await db.Notifications
            .Where(n => !n.Sent && n.ScheduledSendDate <= now
                     && (n.NextRetryAt == null || n.NextRetryAt <= now))
            .Select(n => n.NotificationId)
            .ToListAsync(ct);

        foreach (var id in due)
        {
            var leaseEnd = now.Add(NotificationLease);
            // Atomic claim: only the instance that moves NextRetryAt from due to the lease owns it.
            var claimed = await ClaimNotificationAsync(db, id, now, leaseEnd, ct);
            if (!claimed) continue;

            var n = await db.Notifications.SingleOrDefaultAsync(x => x.NotificationId == id, ct);
            if (n is null || n.Sent) continue;
            try
            {
                var result = await delivery.SendAsync(n, ct);
                n.Attempts += 1;
                if (result.Success)
                {
                    n.Sent = true;
                    n.SentAt = now;
                    n.LastError = null;
                    n.NextRetryAt = null;
                }
                else
                {
                    // Never claim delivery when the transport reported failure.
                    n.LastError = result.Error ?? "Notification delivery reported failure.";
                    n.NextRetryAt = now.Add(TimeSpan.FromMinutes(Math.Min(60, Math.Pow(2, n.Attempts))));
                }
            }
            catch (Exception ex)
            {
                n.Attempts += 1;
                n.LastError = ex.Message;
                n.NextRetryAt = now.Add(TimeSpan.FromMinutes(Math.Min(60, Math.Pow(2, n.Attempts))));
            }
            await db.SaveChangesAsync(ct);
        }
    }
}