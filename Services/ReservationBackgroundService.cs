using AirlineReservation.Data;
using AirlineReservation.Models;
using AirlineReservation.Services;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Services;

public class ReservationBackgroundService(
    IServiceScopeFactory scopes,
    INotificationDelivery delivery,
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
                var now = DateTime.UtcNow;

                // Expire blocked holds once departure is within 14 days and release their seats.
                var candidates = await db.Bookings.Include(x => x.Flight)
                    .Where(x => x.BookingType == BookingType.Blocked && x.BookingStatus == BookingStatus.Active)
                    .ToListAsync(stoppingToken);
                var blocked = candidates.Where(x => x.Flight.Departure <= now.AddDays(14)).ToList();
                foreach (var b in blocked)
                {
                    b.BookingStatus = BookingStatus.Cancelled;
                    b.CancellationNumber ??= $"CAN-{now:HHmmssfff}";
                    b.UpdatedAt = now;
                    // Release seats back to the cabin actually purchased (Business holds release Business seats).
                    FareCalculator.AdjustSeats(b.Flight, b.SeatClassId, b.PassengerCount);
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
