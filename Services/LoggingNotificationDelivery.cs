using AirlineReservation.Models;

namespace AirlineReservation.Services;

/// <summary>
/// Development preview transport: records the delivery in application logs. This is NOT a real
/// email send — the log line is explicitly marked PREVIEW so it never claims a message was
/// actually delivered. A production SMTP provider replaces this single DI registration; the
/// worker's retry/idempotency logic stays unchanged.
/// </summary>
public sealed class LoggingNotificationDelivery(ILogger<LoggingNotificationDelivery> logger) : INotificationDelivery
{
    public Task<NotificationDeliveryResult> SendAsync(Notification notification, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            var bookingRef = notification.Booking?.ConfirmationNumber ?? notification.Booking?.BlockingNumber ?? notification.BookingId.ToString();
            logger.LogInformation("PREVIEW (no SMTP configured — email NOT actually sent): would deliver notification {NotificationId} ({Type}) to user {UserId} for booking {BookingRef} (scheduled {Scheduled:u}).",
                notification.NotificationId, notification.Type, notification.UserId, bookingRef, notification.ScheduledSendDate);
            return Task.FromResult(new NotificationDeliveryResult(true, null));
        }
        catch (Exception ex)
        {
            return Task.FromResult(new NotificationDeliveryResult(false, ex.Message));
        }
    }
}
