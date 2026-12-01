using AirlineReservation.Models;

namespace AirlineReservation.Services;

public sealed record NotificationDeliveryResult(bool Success, string? Error);

/// <summary>Notification transport abstraction. Swap the implementation for SMTP/SMS/push without touching the worker.</summary>
public interface INotificationDelivery
{
    Task<NotificationDeliveryResult> SendAsync(Notification notification, CancellationToken ct = default);
}
