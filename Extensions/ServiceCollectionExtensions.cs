using AirlineReservation.Data;
using AirlineReservation.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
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

            services.AddAirlineSessionAndCache(configuration, environment);

            services.AddScoped<PaymentOrchestrator>();
            services.AddScoped<ReservationService>();
            services.AddScoped<FlightSearchService>();
            services.AddScoped<PromoCodeService>();
            services.AddScoped<SeatMapService>();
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
                // Shared with delivery so the validated sender is exactly the sender MailMessage uses.
                SmtpSettings.ValidateForProduction(configuration);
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

        /// <summary>
        /// Configures MVC session state and its data-protection key ring.
        /// Development/Staging fall back to an in-memory single-instance cache; Production requires
        /// a shared Redis cache and a shared persistent key-ring path so multiple instances can
        /// decrypt the same session cookies and see the same session data.
        /// </summary>
        public static IServiceCollection AddAirlineSessionAndCache(
            this IServiceCollection services,
            IConfiguration configuration,
            IHostEnvironment environment)
        {
            var redisConnection = configuration.GetConnectionString("Redis");
            if (string.IsNullOrWhiteSpace(redisConnection))
                redisConnection = configuration["Redis:ConnectionString"];

            if (!string.IsNullOrWhiteSpace(redisConnection))
            {
                services.AddStackExchangeRedisCache(options =>
                {
                    options.Configuration = redisConnection;
                    // Key prefix keeps multiple applications sharing one Redis instance apart.
                    options.InstanceName = configuration["Redis:InstanceName"] ?? "airline:";
                });
            }
            else
            {
                // Explicitly single-instance. This must never be presented as multi-instance ready.
                services.AddDistributedMemoryCache();
                if (environment.IsProduction())
                    throw new InvalidOperationException(
                        "ConnectionStrings:Redis (or Redis:ConnectionString) is required in Production so sessions and cache are shared across instances. The in-memory distributed cache is single-instance only.");
            }

            var keysPath = configuration["DataProtection:KeysPath"];
            if (!string.IsNullOrWhiteSpace(keysPath))
            {
                services.AddDataProtection()
                    .PersistKeysToFileSystem(new DirectoryInfo(keysPath))
                    .SetApplicationName(configuration["DataProtection:ApplicationName"] ?? "AirlineReservation");
            }
            else if (environment.IsProduction())
            {
                throw new InvalidOperationException(
                    "DataProtection:KeysPath is required in Production. Session cookies are protected by the data-protection key ring, so every instance must persist and share the same keys (for example a mounted shared volume).");
            }

            services.AddSession(options =>
            {
                options.Cookie.HttpOnly = true;
                options.Cookie.IsEssential = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = environment.IsProduction() ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
            });

            return services;
        }
    }
}
