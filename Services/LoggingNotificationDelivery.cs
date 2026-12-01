using AirlineReservation.Models;

namespace AirlineReservation.Services;

/// <summary>
/// Development transport: records the delivery in application logs. A production provider can
/// replace this single DI registration; the worker's retry/idempotency logic stays unchanged.
/// </summary>
public sealed class LoggingNotificationDelivery(ILogger<LoggingNotificationDelivery> logger) : INotificationDelivery
{
    public Task<NotificationDeliveryResult> SendAsync(Notification notification, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            var bookingRef = notification.Booking?.ConfirmationNumber ?? notification.Booking?.BlockingNumber ?? notification.BookingId.ToString();
            logger.LogInformation("Delivering notification {NotificationId} ({Type}) to user {UserId} for booking {BookingRef} (scheduled {Scheduled:u}).",
                notification.NotificationId, notification.Type, notification.UserId, bookingRef, notification.ScheduledSendDate);
            return Task.FromResult(new NotificationDeliveryResult(true, null));
        }
        catch (Exception ex)
        {
            return Task.FromResult(new NotificationDeliveryResult(false, ex.Message));
        }
    }
}
