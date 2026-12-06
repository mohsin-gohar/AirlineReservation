#pragma warning disable CS1998
using System.Net.Mail;
using AirlineReservation.Extensions;
using AirlineReservation.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace AirlineReservation.Tests;

// Phase 26/28 - SMTP configuration. Tests exercise the REAL validation used by DI and the
// exact sender resolution used by delivery, instead of a duplicated private mirror.
public class Phase26NotificationConfigTests
{
    private static IConfiguration Config(Dictionary<string, string?> values)
        => new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    private static Dictionary<string, string?> ValidSmtp() => new()
    {
        ["Notifications:Smtp:Host"] = "smtp.example.com",
        ["Notifications:Smtp:Port"] = "587",
        ["Notifications:Smtp:Sender"] = "noreply@example.com",
        ["Notifications:Smtp:EnableSsl"] = "true"
    };

    [Fact]
    public void ProductionSmtp_ValidConfiguration_DoesNotThrow()
    {
        SmtpSettings.ValidateForProduction(Config(ValidSmtp())); // no exception
    }

    [Theory]
    [InlineData("Notifications:Smtp:Host", "")]
    [InlineData("Notifications:Smtp:Port", "0")]
    [InlineData("Notifications:Smtp:Port", "70000")]
    [InlineData("Notifications:Smtp:Sender", "not-an-email")]
    [InlineData("Notifications:Smtp:EnableSsl", "false")]
    public void ProductionSmtp_InvalidValues_Throw(string key, string value)
    {
        var values = ValidSmtp();
        values[key] = value;
        var ex = Assert.Throws<InvalidOperationException>(() => SmtpSettings.ValidateForProduction(Config(values)));
        Assert.DoesNotContain("password", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ProductionSmtp_MissingSender_Throws()
    {
        var values = ValidSmtp();
        values.Remove("Notifications:Smtp:Sender");
        Assert.Throws<InvalidOperationException>(() => SmtpSettings.ValidateForProduction(Config(values)));
    }

    [Fact]
    public void EffectiveSender_MatchesTheAddressUsedForMailMessage()
    {
        var cfg = Config(ValidSmtp());
        SmtpSettings.ValidateForProduction(cfg);
        var resolved = SmtpSettings.ResolveSender(cfg);
        Assert.Equal("noreply@example.com", resolved);
        using var message = new MailMessage(resolved!, "user@example.com", "subject", "body");
        Assert.Equal("noreply@example.com", message.From!.Address);
    }

    [Fact]
    public void SenderResolution_PrefersCanonicalThenLegacyFromThenUser()
    {
        Assert.Equal("canonical@example.com", SmtpSettings.ResolveSender(Config(new()
        {
            ["Notifications:Smtp:Sender"] = "canonical@example.com",
            ["Notifications:Smtp:From"] = "legacy@example.com",
            ["Notifications:Smtp:User"] = "user@example.com"
        })));
        Assert.Equal("legacy@example.com", SmtpSettings.ResolveSender(Config(new()
        {
            ["Notifications:Smtp:From"] = "legacy@example.com",
            ["Notifications:Smtp:User"] = "user@example.com"
        })));
        Assert.Equal("user@example.com", SmtpSettings.ResolveSender(Config(new()
        {
            ["Notifications:Smtp:User"] = "user@example.com"
        })));
    }

    [Fact]
    public void ProductionSmtp_ConflictingSenderAndFrom_Throws()
    {
        var values = ValidSmtp();
        values["Notifications:Smtp:From"] = "other@example.com";
        var ex = Assert.Throws<InvalidOperationException>(() => SmtpSettings.ValidateForProduction(Config(values)));
        Assert.Contains("consistent sender", ex.Message);
    }

    [Fact]
    public void Credentials_MustBeCompleteWhenEitherHalfIsSupplied()
    {
        var userOnly = Config(new() { ["Notifications:Smtp:User"] = "smtp-user" });
        Assert.Throws<InvalidOperationException>(() => SmtpSettings.ValidateCredentials(userOnly));

        var passOnly = Config(new() { ["Notifications:Smtp:Password"] = "smtp-pass" });
        Assert.Throws<InvalidOperationException>(() => SmtpSettings.ValidateCredentials(passOnly));

        var both = Config(new() { ["Notifications:Smtp:User"] = "smtp-user", ["Notifications:Smtp:Password"] = "smtp-pass" });
        SmtpSettings.ValidateCredentials(both); // no exception
    }

    [Fact]
    public void Di_SmtpHostConfigured_ResolvesRealSmtpTransport()
    {
        var cfg = Config(ValidSmtp());
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(cfg);
        services.AddLogging();
        services.AddAirlineReservation(cfg, new FakeEnv(Environments.Development));
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        Assert.IsType<SmtpNotificationDelivery>(scope.ServiceProvider.GetRequiredService<INotificationDelivery>());
    }

    [Fact]
    public void Di_NoSmtpHost_ResolvesLoggingPreviewTransport()
    {
        var cfg = Config(new());
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(cfg);
        services.AddLogging();
        services.AddAirlineReservation(cfg, new FakeEnv(Environments.Development));
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        Assert.IsType<LoggingNotificationDelivery>(scope.ServiceProvider.GetRequiredService<INotificationDelivery>());
    }

    [Fact]
    public void Di_Production_CannotSilentlyUseLoggingProvider()
    {
        var cfg = Config(new() { ["Notifications:Provider"] = "logging" });
        var services = new ServiceCollection();
        Assert.Throws<InvalidOperationException>(() =>
            services.AddAirlineReservation(cfg, new FakeEnv(Environments.Production)));
    }

    private sealed class FakeEnv(string name) : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "AirlineReservation.Tests";
        public string WebRootPath { get; set; } = Path.Combine(Path.GetTempPath(), "skypulse-tests");
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string ContentRootPath { get; set; } = Path.Combine(Path.GetTempPath(), "skypulse-tests");
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
