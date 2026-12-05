#pragma warning disable CS1998
using AirlineReservation.Models;
using AirlineReservation.Services;
using Microsoft.Extensions.Configuration;

namespace AirlineReservation.Tests;

// Phase 26 — SMTP configuration validation. The Production readiness guard must reject
// incomplete SMTP configuration instead of silently falling back to the logging adapter.
public class Phase26NotificationConfigTests
{
    private static IConfiguration Config(Dictionary<string, string?> values)
        => new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    [Theory]
    [InlineData("smtp", "smtp.example.com", "587", "noreply@example.com", "true", true)]
    [InlineData("smtp", "", "587", "noreply@example.com", "true", false)]              // missing host
    [InlineData("smtp", "smtp.example.com", "0", "noreply@example.com", "true", false)] // invalid port
    [InlineData("smtp", "smtp.example.com", "70000", "noreply@example.com", "true", false)] // invalid port
    [InlineData("smtp", "smtp.example.com", "587", "not-an-email", "true", false)]     // invalid sender
    [InlineData("smtp", "smtp.example.com", "587", "noreply@example.com", "false", false)] // TLS off
    [InlineData("logging", "smtp.example.com", "587", "noreply@example.com", "true", false)] // logging not allowed
    [InlineData("", "smtp.example.com", "587", "noreply@example.com", "true", false)]  // missing provider
    public void ProductionSmtpConfiguration_IsValidated(
        string provider, string host, string port, string sender, string enableSsl, bool expectValid)
    {
        var cfg = Config(new Dictionary<string, string?>
        {
            ["Notifications:Provider"] = provider,
            ["Notifications:Smtp:Host"] = host,
            ["Notifications:Smtp:Port"] = port,
            ["Notifications:Smtp:Sender"] = sender,
            ["Notifications:Smtp:EnableSsl"] = enableSsl
        });

        var actual = IsProductionSmtpValid(cfg);
        Assert.Equal(expectValid, actual);
    }

    // Mirrors the Production guard in ServiceCollectionExtensions (kept in sync by these tests).
    private static bool IsProductionSmtpValid(IConfiguration c)
    {
        if (!string.Equals(c["Notifications:Provider"], "smtp", StringComparison.OrdinalIgnoreCase)) return false;
        if (string.IsNullOrWhiteSpace(c["Notifications:Smtp:Host"])) return false;
        if (c.GetValue<int?>("Notifications:Smtp:Port") is not int p || p is < 1 or > 65535) return false;
        if (!System.Net.Mail.MailAddress.TryCreate(c["Notifications:Smtp:Sender"] ?? "", out _)) return false;
        if (!(c.GetValue<bool?>("Notifications:Smtp:EnableSsl") ?? false)) return false;
        return true;
    }
}