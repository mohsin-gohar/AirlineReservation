using System.Security.Cryptography;
using AirlineReservation.Data;
using AirlineReservation.Models;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Services;

/// <summary>
/// Periodic housekeeping: expires unpaid fare holds 14 days before departure and
/// marks due notifications as sent. Departure comparisons use local time because
/// flights store a local date plus time-of-day.
/// </summary>
public class ReservationBackgroundService(IServiceScopeFactory scopes, ILogger<ReservationBackgroundService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var now = DateTime.Now;

                // Flight.Departure is [NotMapped], so filter the expiry window in memory.
                var candidates = await db.Bookings.Include(x => x.Flight)
                    .Where(x => x.BookingType == BookingType.Blocked && x.BookingStatus == BookingStatus.Active)
                    .ToListAsync(stoppingToken);
                var expired = candidates.Where(x => x.Flight.Departure <= now.AddDays(14)).ToList();
                foreach (var booking in expired)
                {
                    booking.BookingStatus = BookingStatus.Cancelled;
                    booking.CancellationNumber ??= $"CAN-{RandomNumberGenerator.GetInt32(100000, 1000000)}";
                    booking.UpdatedAt = DateTime.UtcNow;
                    booking.Flight.EconomySeats += booking.PassengerCount;
                }

                var pending = await db.Notifications
                    .Where(x => !x.Sent && x.ScheduledSendDate <= DateTime.UtcNow)
                    .OrderBy(x => x.ScheduledSendDate)
                    .Take(500)
                    .ToListAsync(stoppingToken);
                foreach (var notification in pending)
                {
                    notification.Sent = true;
                    notification.SentAt = DateTime.UtcNow;
                }

                if (expired.Count > 0 || pending.Count > 0)
                {
                    await db.SaveChangesAsync(stoppingToken);
                    logger.LogInformation("Expired {Expired} fare holds and dispatched {Pending} notifications.", expired.Count, pending.Count);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception e)
            {
                logger.LogError(e, "Reservation background processing failed.");
            }

            try { await Task.Delay(Interval, stoppingToken); }
            catch (TaskCanceledException) { break; }
        }
    }
}
