using System.Net;
using System.Net.Mail;
using AirlineReservation.Data;
using AirlineReservation.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace AirlineReservation.Services;

/// <summary>
/// Real SMTP email transport behind <see cref="INotificationDelivery"/>. Enabled only when
/// <c>Notifications:Provider</c> is "smtp" (or SMTP credentials are configured). It resolves the
/// recipient and booking reference from the database so the worker stays transport-agnostic.
/// Delivery failures are surfaced to the worker's retry/idempotency loop unchanged.
/// </summary>
public sealed class SmtpNotificationDelivery(
    ApplicationDbContext db,
    IConfiguration configuration,
    ILogger<SmtpNotificationDelivery> logger) : INotificationDelivery
{
    public async Task<NotificationDeliveryResult> SendAsync(Notification notification, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == notification.UserId, ct);
            var recipient = user?.Email;
            if (string.IsNullOrWhiteSpace(recipient))
                return new NotificationDeliveryResult(false, "Recipient email address is missing.");

            var bookingRef = notification.Booking?.ConfirmationNumber
                ?? notification.Booking?.BlockingNumber
                ?? notification.BookingId.ToString();

            var (subject, body) = BuildMessage(notification, bookingRef, user);
            await SendEmailAsync(recipient, subject, body, ct);
            return new NotificationDeliveryResult(true, null);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "SMTP delivery failed for notification {NotificationId}.", notification.NotificationId);
            return new NotificationDeliveryResult(false, ex.Message);
        }
    }

    public async Task<NotificationDeliveryResult> SendPasswordResetAsync(string email, string resetToken, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(email))
            return new NotificationDeliveryResult(false, "Recipient email address is missing.");
        try
        {
            var rawBaseUrl = configuration["App:PublicBaseUrl"];
            var env = configuration["ASPNETCORE_ENVIRONMENT"] ?? "Development";
            if (string.Equals(env, "Production", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(rawBaseUrl) || rawBaseUrl.Contains("localhost", StringComparison.OrdinalIgnoreCase))
                {
                    logger.LogError("App:PublicBaseUrl must be configured in Production and cannot contain localhost.");
                    return new NotificationDeliveryResult(false, "Missing or invalid production App:PublicBaseUrl configuration.");
                }
            }

            var baseUrl = (rawBaseUrl ?? "http://localhost:5000").TrimEnd('/');
            var link = $"{baseUrl}/Account/ResetPassword?token={Uri.EscapeDataString(resetToken)}";
            var body = $"Hi,\n\nWe received a request to reset your SkyPulse password. Open the link below within one hour to choose a new password:\n\n{link}\n\nIf you did not request this, you can safely ignore this email.\n\n— SkyPulse Airlines";
            await SendEmailAsync(email, "SkyPulse password reset", body, ct);
            return new NotificationDeliveryResult(true, null);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "SMTP password-reset delivery failed safely without exposing credentials.");
            return new NotificationDeliveryResult(false, ex.Message);
        }
    }

    private async Task SendEmailAsync(string recipient, string subject, string body, CancellationToken ct)
    {
        var host = configuration["Notifications:Smtp:Host"];
        var port = int.TryParse(configuration["Notifications:Smtp:Port"], out var p) ? p : 587;
        var user = configuration[SmtpSettings.UserKey];
        var pass = configuration[SmtpSettings.PasswordKey];
        // Same resolution as startup validation (SmtpSettings), never a different key.
        var from = SmtpSettings.ResolveSender(configuration) ?? "no-reply@skypulse.local";
        var enableSsl = !string.Equals(configuration[SmtpSettings.EnableSslKey], "false", StringComparison.OrdinalIgnoreCase);

        using var client = new SmtpClient(host, port) { EnableSsl = enableSsl };
        if (!string.IsNullOrWhiteSpace(user))
            client.Credentials = new NetworkCredential(user, pass);

        using var message = new MailMessage(from, recipient, subject, body);
        await client.SendMailAsync(message, ct);
    }

    private static (string Subject, string Body) BuildMessage(Notification n, string bookingRef, User? user)
    {
        var name = user is null ? "Guest" : $"{user.FirstName} {user.LastName}";
        return n.Type switch
        {
            NotificationType.BlockingReminder => (
                $"SkyPulse fare hold reminder — booking {bookingRef}",
                $"Hi {name},\n\nYour blocked fare for booking {bookingRef} must be confirmed before the hold expires. Visit your bookings to confirm and secure your seats.\n\n— SkyPulse Airlines"),
            NotificationType.ScheduleChange => (
                $"SkyPulse schedule change — booking {bookingRef}",
                $"Hi {name},\n\nYour flight schedule for booking {bookingRef} has changed. Please review your updated itinerary and boarding pass in your bookings.\n\n— SkyPulse Airlines"),
            NotificationType.Cancellation => (
                $"SkyPulse cancellation confirmed — booking {bookingRef}",
                $"Hi {name},\n\nYour booking {bookingRef} has been cancelled. Any policy-based refund has been issued to your original payment method, and all seats held by this booking have been released. A cancellation reference will appear on your booking record.\n\n— SkyPulse Airlines"),
            _ => (
                $"SkyPulse e-ticket confirmation — booking {bookingRef}",
                $"Hi {name},\n\nYour booking {bookingRef} is confirmed. Your e-ticket and itinerary are available in your bookings.\n\n— SkyPulse Airlines")
        };
    }
}