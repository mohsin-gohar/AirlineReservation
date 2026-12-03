using AirlineReservation.Data;
using AirlineReservation.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Services;

/// <summary>
/// Applies pending EF Core migrations at startup, provisions administrators securely, and (only when
/// explicitly enabled) refreshes demo flight dates into the bookable 90-day horizon. Every operation
/// is idempotent and safe to run on every boot; production data is never overwritten.
/// </summary>
public class DbInitializer(
    IServiceScopeFactory scopes,
    ILogger<DbInitializer> logger,
    IConfiguration configuration,
    Microsoft.Extensions.Hosting.IHostEnvironment environment) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
            var isInMemory = db.Database.ProviderName?.Contains("InMemory", StringComparison.OrdinalIgnoreCase) == true;

            if (isInMemory)
            {
                await db.Database.EnsureCreatedAsync(stoppingToken); // in-memory databases do not support migrations
            }
            else
                await db.Database.MigrateAsync(stoppingToken);

            await ProvisionAdminsAsync(db, hasher, stoppingToken);
            await EnsureDemoFlightsInHorizonAsync(db, isInMemory, stoppingToken);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Database initialization failed; the app will start but database-backed pages may error.");
        }
    }

    /// <summary>
    /// Provisions administrators without ever persisting a plaintext password.
    /// Development: creates a demo admin (hashed) if none exists.
    /// Production: provisions from Admin:Email + Admin:Password (or Admin:PasswordHash) when supplied;
    /// otherwise logs a clear warning and creates no predictable account.
    /// </summary>
    private async Task ProvisionAdminsAsync(ApplicationDbContext db, IPasswordHasher<User> hasher, CancellationToken ct)
    {
        if (environment.IsDevelopment())
        {
            var demo = await db.Users.FirstOrDefaultAsync(x => x.Email == "demo@example.com", ct);
            if (demo is null)
            {
                demo = new User
                {
                    Email = "demo@example.com", FirstName = "Demo", LastName = "Traveler",
                    Role = UserRole.Admin, SkyMiles = 2500, CreatedAt = DateTime.UtcNow
                };
                demo.PasswordHash = hasher.HashPassword(demo, "ChangeMe123!"); // development-only demo credential
                db.Users.Add(demo);
                await db.SaveChangesAsync(ct);
                logger.LogInformation("Development demo admin provisioned (demo@example.com / ChangeMe123!).");
            }
            else if (string.IsNullOrEmpty(demo.PasswordHash))
            {
                demo.PasswordHash = hasher.HashPassword(demo, "ChangeMe123!");
                demo.Password = string.Empty;
                await db.SaveChangesAsync(ct);
            }
            return;
        }

        // Production / Staging: provision only from explicit configuration.
        var adminEmail = configuration["Admin:Email"];
        var adminPassword = configuration["Admin:Password"];
        if (string.IsNullOrWhiteSpace(adminEmail) || string.IsNullOrWhiteSpace(adminPassword))
        {
            logger.LogWarning("No Admin:Email/Admin:Password configured; no administrator was provisioned. Set these environment values to create the first admin securely.");
            return;
        }
        var existing = await db.Users.FirstOrDefaultAsync(x => x.Email == adminEmail, ct);
        if (existing is null)
        {
            var admin = new User
            {
                Email = adminEmail.Trim(), FirstName = configuration["Admin:FirstName"] ?? "Admin",
                LastName = configuration["Admin:LastName"] ?? "User", Role = UserRole.Admin, SkyMiles = 0, CreatedAt = DateTime.UtcNow
            };
            admin.PasswordHash = hasher.HashPassword(admin, adminPassword);
            db.Users.Add(admin);
            await db.SaveChangesAsync(ct);
            logger.LogInformation("Production administrator provisioned securely from configuration.");
        }
    }

    /// <summary>
    /// Ensures a fresh demo has bookable flights within the 90-day search horizon. Runs only for the
    /// in-memory provider or when Seed:DemoFlights is explicitly true. It only touches flights that are
    /// already in the past AND have no active bookings, so it is idempotent and never overwrites
    /// production data or flights that passengers have already booked.
    /// </summary>
    private async Task EnsureDemoFlightsInHorizonAsync(ApplicationDbContext db, bool isInMemory, CancellationToken ct)
    {
        var enabled = isInMemory || string.Equals(configuration["Seed:DemoFlights"], "true", StringComparison.OrdinalIgnoreCase);
        if (!enabled) return;

        var today = DateTime.Today;
        var horizonEnd = today.AddDays(FlightSearchService.MaxSearchHorizonDays);
        var hasFutureFlight = await db.Flights.AnyAsync(x => x.FlightStatus == FlightStatus.Scheduled && x.DepartureDate.Date >= today && x.DepartureDate.Date <= horizonEnd, ct);
        if (hasFutureFlight) return; // already seeded within the horizon — nothing to do (idempotent)

        // Only adjust past-dated demo flights that have no active bookings.
        var activeFlightIds = await db.Bookings.Where(b => b.BookingStatus == BookingStatus.Active).Select(b => b.FlightId).Distinct().ToListAsync(ct);
        var flights = await db.Flights.OrderBy(x => x.FlightId).ToListAsync(ct);
        var schedules = await db.FlightSchedules.ToListAsync(ct);
        var spreadDays = new[] { 14, 21, 28, 35, 45, 60 };
        var changed = false;
        for (var i = 0; i < flights.Count; i++)
        {
            var flight = flights[i];
            if (flight.DepartureDate.Date >= today) continue;      // already future — leave untouched
            if (activeFlightIds.Contains(flight.FlightId)) continue; // booked — never overwrite
            var target = today.AddDays(spreadDays[i % spreadDays.Length]);
            flight.DepartureDate = target;
            foreach (var schedule in schedules.Where(s => s.FlightId == flight.FlightId))
                schedule.DepartureDate = target;
            changed = true;
        }
        if (changed)
        {
            await db.SaveChangesAsync(ct);
            logger.LogInformation("Demo flights refreshed into the {Days}-day search horizon (no booked flights were modified).", FlightSearchService.MaxSearchHorizonDays);
        }
    }
}