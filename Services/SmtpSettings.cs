using System.Net.Mail;
using Microsoft.Extensions.Configuration;

namespace AirlineReservation.Services;

/// <summary>
/// Single source of truth for SMTP configuration. Startup validation and the actual
/// <see cref="SmtpNotificationDelivery"/> resolve the SAME effective sender from here, so a
/// validated configuration can never differ from the address used in <see cref="MailMessage"/>.
/// Error messages never contain credentials.
/// </summary>
public static class SmtpSettings
{
    public const string HostKey = "Notifications:Smtp:Host";
    public const string PortKey = "Notifications:Smtp:Port";
    public const string UserKey = "Notifications:Smtp:User";
    public const string PasswordKey = "Notifications:Smtp:Password";
    public const string SenderKey = "Notifications:Smtp:Sender";
    public const string FromKey = "Notifications:Smtp:From";
    public const string EnableSslKey = "Notifications:Smtp:EnableSsl";

    /// <summary>
    /// Exact sender resolution used by delivery: Sender (canonical), then legacy From alias,
    /// then the SMTP user. Returns null when none is configured.
    /// </summary>
    public static string? ResolveSender(IConfiguration configuration)
    {
        var sender = configuration[SenderKey];
        if (!string.IsNullOrWhiteSpace(sender)) return sender.Trim();
        var from = configuration[FromKey];
        if (!string.IsNullOrWhiteSpace(from)) return from.Trim();
        var user = configuration[UserKey];
        return string.IsNullOrWhiteSpace(user) ? null : user.Trim();
    }

    /// <summary>
    /// Strict production validation. Throws <see cref="InvalidOperationException"/> with a
    /// secret-free message when SMTP cannot be used for real delivery.
    /// </summary>
    public static void ValidateForProduction(IConfiguration configuration)
    {
        if (string.IsNullOrWhiteSpace(configuration[HostKey]))
            throw new InvalidOperationException($"{HostKey} is required in Production.");

        var port = configuration.GetValue<int?>(PortKey);
        if (port is null || port is < 1 or > 65535)
            throw new InvalidOperationException($"{PortKey} must be a valid TCP port (1-65535) in Production.");

        var sender = ResolveSender(configuration);
        if (string.IsNullOrWhiteSpace(sender) || !MailAddress.TryCreate(sender, out _))
            throw new InvalidOperationException($"{SenderKey} must be a valid email address in Production (the same value used by delivery).");

        // An explicit Sender is canonical; a conflicting legacy From value is ambiguous and unsafe.
        var legacyFrom = configuration[FromKey];
        if (!string.IsNullOrWhiteSpace(configuration[SenderKey]) && !string.IsNullOrWhiteSpace(legacyFrom)
            && !string.Equals(configuration[SenderKey]!.Trim(), legacyFrom.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"{SenderKey} and {FromKey} are both set but differ; configure one consistent sender.");

        if (!(configuration.GetValue<bool?>(EnableSslKey) ?? false))
            throw new InvalidOperationException($"{EnableSslKey} must be true in Production; implicit TLS is required.");

        ValidateCredentials(configuration);
    }

    /// <summary>Credentials must be complete when either half is supplied. Never echoes values.</summary>
    public static void ValidateCredentials(IConfiguration configuration)
    {
        var user = configuration[UserKey];
        var password = configuration[PasswordKey];
        var hasUser = !string.IsNullOrWhiteSpace(user);
        var hasPassword = !string.IsNullOrWhiteSpace(password);
        if (hasUser != hasPassword)
            throw new InvalidOperationException($"{UserKey} and {PasswordKey} must both be configured, or neither for anonymous relay.");
    }
}
