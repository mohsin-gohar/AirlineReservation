using AirlineReservation.Models;

namespace AirlineReservation.Services;

public sealed record NotificationDeliveryResult(bool Success, string? Error);

/// <summary>Notification transport abstraction. Swap the implementation for SMTP/SMS/push without touching the worker.</summary>
public interface INotificationDelivery
{
    Task<NotificationDeliveryResult> SendAsync(Notification notification, CancellationToken ct = default);

    /// <summary>
    /// Delivers a password-reset message. Transports that cannot send transactional email keep the
    /// default (non-fatal) implementation so adding this capability never breaks existing transports.
    /// </summary>
    Task<NotificationDeliveryResult> SendPasswordResetAsync(string email, string resetToken, CancellationToken ct = default)
        => Task.FromResult(new NotificationDeliveryResult(false, "This transport does not support password-reset email."));
}
