using AirlineReservation.Data;
using AirlineReservation.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.AspNetCore.RateLimiting;

namespace AirlineReservation.Extensions
{
    public static class ServiceCollectionExtensions
    {
        public static IServiceCollection AddAirlineReservation(
            this IServiceCollection services,
            IConfiguration configuration,
            IWebHostEnvironment environment)
        {
            services.AddControllersWithViews();

            // Development-only convenience: run on an in-memory database when no SQL Server is available.
            // Production always uses SQL Server; this branch can never activate outside Development.
            var useInMemory = environment.IsDevelopment()
                && string.Equals(configuration["Database:Provider"], "InMemory", StringComparison.OrdinalIgnoreCase);

            services.AddDbContext<ApplicationDbContext>(options =>
            {
                if (useInMemory)
                    options.UseInMemoryDatabase("AirlineReservation.Development");
                else
                    options.UseSqlServer(configuration.GetConnectionString("DefaultConnection"));
            });

            services.AddRateLimiter(options =>
            {
                options.AddFixedWindowLimiter("public-lookup", o => { o.PermitLimit = 30; o.Window = TimeSpan.FromMinutes(1); o.QueueLimit = 0; });
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            });

            services.AddDistributedMemoryCache();
            services.AddSession(options =>
            {
                options.Cookie.HttpOnly = true;
                options.Cookie.IsEssential = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = environment.IsProduction() ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
            });

            services.AddScoped<ReservationService>();
            services.AddScoped<FlightSearchService>();
            // Durable reconciliation of external payment operations whose provider and ledger
            // phases diverged (provider succeeded but ledger failed, or vice-versa).
            services.AddScoped<PaymentReconciliationService>();
            // Sandbox payment is NOT a real production provider. In Production, require an
            // IMPLEMENTED real provider; an arbitrary string must NOT satisfy readiness, and the
            // sandbox gateway must never be registered as a production gateway.
            var implementedProviders = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // no real gateway adapter implemented yet
            if (environment.IsProduction())
            {
                var paymentProvider = configuration["Payment:Provider"];
                if (string.IsNullOrWhiteSpace(paymentProvider) || !implementedProviders.Contains(paymentProvider))
                    throw new InvalidOperationException("Payment:Provider must name an implemented real payment provider in Production. No real gateway adapter is configured; sandbox and arbitrary provider strings are not production-ready.");
                // Production notifications must name a genuinely implemented provider AND carry valid
                // configuration. An arbitrary non-empty string must not satisfy readiness, and the
                // logging/preview adapter must never be selected in Production.
                var notificationProvider = configuration["Notifications:Provider"];
                if (!string.Equals(notificationProvider, "smtp", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Notifications:Provider must be 'smtp' in Production; the logging/preview adapter is not a production transport.");
                var smtpHostProd = configuration["Notifications:Smtp:Host"];
                if (string.IsNullOrWhiteSpace(smtpHostProd))
                    throw new InvalidOperationException("Notifications:Smtp:Host is required in Production.");
                var smtpPort = configuration.GetValue<int?>("Notifications:Smtp:Port");
                if (smtpPort is null || smtpPort is < 1 or > 65535)
                    throw new InvalidOperationException("Notifications:Smtp:Port must be a valid TCP port (1-65535) in Production.");
                var sender = configuration["Notifications:Smtp:Sender"];
                if (string.IsNullOrWhiteSpace(sender) || !System.Net.Mail.MailAddress.TryCreate(sender, out _))
                    throw new InvalidOperationException("Notifications:Smtp:Sender must be a valid email address in Production.");
                if (!(configuration.GetValue<bool?>("Notifications:Smtp:EnableSsl") ?? false))
                    throw new InvalidOperationException("Notifications:Smtp:EnableSsl must be true in Production; implicit TLS is required.");
            }
            // Sandbox gateway is registered only outside Production (Development/Staging demo checkout).
            services.AddSingleton<IPaymentGateway, SandboxPaymentGateway>();
            // Notification transport: SMTP only when explicitly configured with a host; otherwise the
            // clearly identified development preview/log adapter (which never claims a real email was
            // sent). Production readiness is enforced above, so this fallback is unreachable there.
            var smtpHost = configuration["Notifications:Smtp:Host"];
            if (!string.IsNullOrWhiteSpace(smtpHost))
                services.AddScoped<INotificationDelivery, SmtpNotificationDelivery>();
            else
                services.AddScoped<INotificationDelivery, LoggingNotificationDelivery>();
            services.AddHostedService<ReservationBackgroundService>();
            services.AddHostedService<DbInitializer>();

            services.AddScoped<IPasswordHasher<Models.User>, PasswordHasher<Models.User>>();

            services.AddAuthorization(options =>
            {
                options.AddPolicy("Admin", policy => policy.RequireRole("Admin"));
                options.AddPolicy("Clerk", policy => policy.RequireRole("Clerk"));
                options.AddPolicy("AdminClerk", policy => policy.RequireRole("Admin", "Clerk"));
                options.AddPolicy("RegisteredUser", policy => policy.RequireRole("RegisteredUser"));
                options.AddPolicy("Guest", policy => policy.RequireRole("Guest"));
                options.AddPolicy("BookingAccess", policy => policy.RequireRole("Admin", "Clerk", "RegisteredUser"));
            });

            return services;
        }
    }
}
