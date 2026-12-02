using AirlineReservation.Data;
using AirlineReservation.Models;
using AirlineReservation.Services;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Services;

public class ReservationBackgroundService(
    IServiceScopeFactory scopes,
    ILogger<ReservationBackgroundService> logger) : BackgroundService
{
    private const int MaxAttempts = 5;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                // Resolve the delivery transport inside the scope so an SMTP adapter can use the
                // scoped DbContext to look up the recipient; the worker itself stays transport-agnostic.
                var delivery = scope.ServiceProvider.GetRequiredService<INotificationDelivery>();
                var now = DateTime.UtcNow;

                // Expire blocked holds once the journey's first departure is within 14 days and
                // release their seats. A round-trip / connecting hold is a single unit: every leg
                // sharing an ItineraryId expires together (governed by the earliest leg) so a
                // journey can never be left half-held with seats stranded on one direction.
                var candidates = await db.Bookings.Include(x => x.Flight)
                    .Where(x => x.BookingType == BookingType.Blocked && x.BookingStatus == BookingStatus.Active)
                    .ToListAsync(stoppingToken);
                var groups = candidates
                    .GroupBy(x => x.ItineraryId ?? -x.BookingId)
                    .Select(g => g.ToList())
                    .ToList();
                foreach (var group in groups)
                {
                    var earliestDeparture = group.Min(x => x.Flight.Departure);
                    if (earliestDeparture > now.AddDays(14)) continue;
                    var cancellationNumber = $"CAN-{now:HHmmssfff}-{group[0].BookingId}";
                    foreach (var b in group)
                    {
                        b.BookingStatus = BookingStatus.Cancelled;
                        b.CancellationNumber ??= cancellationNumber;
                        b.UpdatedAt = now;
                        // Release seats back to the cabin actually purchased (Business holds release Business seats).
                        FareCalculator.AdjustSeats(b.Flight, b.SeatClassId, b.PassengerCount);
                    }
                }

                // Deliver due notifications; failed attempts are retried with linear backoff.
                var pending = await db.Notifications.Include(x => x.Booking)
                    .Where(x => !x.Sent && x.ScheduledSendDate <= now && (x.NextRetryAt == null || x.NextRetryAt <= now))
                    .ToListAsync(stoppingToken);
                foreach (var n in pending)
                {
                    var result = await delivery.SendAsync(n, stoppingToken);
                    if (result.Success)
                    {
                        n.Sent = true;
                        n.SentAt = now;
                        n.NextRetryAt = null;
                        n.LastError = null;
                    }
                    else
                    {
                        n.Attempts++;
                        var error = result.Error ?? "Unknown delivery error.";
                        n.LastError = error.Length > 500 ? error[..500] : error;
                        n.NextRetryAt = n.Attempts >= MaxAttempts ? null : now.AddMinutes(n.Attempts);
                        logger.LogWarning("Notification {NotificationId} delivery failed (attempt {Attempts}/{Max}): {Error}",
                            n.NotificationId, n.Attempts, MaxAttempts, n.LastError);
                    }
                }
                await db.SaveChangesAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception e) { logger.LogError(e, "Reservation background processing failed."); }

            try { await Task.Delay(TimeSpan.FromMinutes(15), stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }
}
