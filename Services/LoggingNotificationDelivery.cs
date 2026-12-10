using AirlineReservation.Models;

namespace AirlineReservation.Services;

/// <summary>
/// Development preview transport: records the delivery in application logs. This is NOT a real
/// email send - the log line is explicitly marked PREVIEW and the result is reported as not
/// delivered so the system never claims a message was actually sent. Configure a real SMTP
/// provider (Notifications:Provider=smtp + SMTP settings) for actual delivery.
/// </summary>
public sealed class LoggingNotificationDelivery(ILogger<LoggingNotificationDelivery> logger) : INotificationDelivery
{
    public Task<NotificationDeliveryResult> SendAsync(Notification notification, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            var bookingRef = notification.Booking?.ConfirmationNumber ?? notification.Booking?.BlockingNumber ?? notification.BookingId.ToString();
            logger.LogWarning("PREVIEW (no SMTP configured - email NOT actually sent): would deliver notification {NotificationId} ({Type}) to user {UserId} for booking {BookingRef} (scheduled {Scheduled:u}).",
                notification.NotificationId, notification.Type, notification.UserId, bookingRef, notification.ScheduledSendDate);
            return Task.FromResult(new NotificationDeliveryResult(false, "PREVIEW: SMTP is not configured; notification was not actually delivered."));
        }
        catch (Exception ex)
        {
            return Task.FromResult(new NotificationDeliveryResult(false, ex.Message));
        }
    }

    public Task<NotificationDeliveryResult> SendPasswordResetAsync(string email, string resetToken, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        // Preview transport: log that a reset WOULD be delivered (never log the token itself).
        logger.LogWarning("PREVIEW (no SMTP configured - email NOT actually sent): would deliver a password-reset link to {Email}.", email);
        return Task.FromResult(new NotificationDeliveryResult(false, "PREVIEW: SMTP is not configured; password reset email was not actually delivered."));
    }
}
