using AirlineReservation.Data;
using AirlineReservation.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Services;

/// <summary>
/// Applies pending EF Core migrations at startup and upgrades the seeded demo
/// account to a hashed password so the JWT API can authenticate it as well.
/// Both operations are idempotent and safe to run on every boot.
/// </summary>
public class DbInitializer(IServiceScopeFactory scopes, ILogger<DbInitializer> logger, Microsoft.Extensions.Hosting.IHostEnvironment environment) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var isInMemory = db.Database.ProviderName?.Contains("InMemory", StringComparison.OrdinalIgnoreCase) == true;
            if (isInMemory)
            {
                await db.Database.EnsureCreatedAsync(stoppingToken); // in-memory databases do not support migrations
                await RefreshDemoFlightDatesAsync(db, stoppingToken);
            }
            else
                await db.Database.MigrateAsync(stoppingToken);
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
            // Development-only demo admin; production must provision Admin securely (no known predictable password).
            var demo = environment.IsDevelopment() ? await db.Users.FirstOrDefaultAsync(x => x.Email == "demo@example.com", stoppingToken) : null;
            if (demo is not null && string.IsNullOrEmpty(demo.PasswordHash))
            {
                // The HasData seed ships a plain-text demo password; hash it once so both
                // the MVC session login and the JWT API accept the same credentials.
                demo.PasswordHash = hasher.HashPassword(demo, demo.Password);
                demo.Password = string.Empty;
                await db.SaveChangesAsync(stoppingToken);
                logger.LogInformation("Demo account password was hashed for secure login.");
            }
        }
        catch (Exception e)
        {
            logger.LogError(e, "Database initialization failed; the app will start but database-backed pages may error.");
        }
    }

    /// <summary>
    /// Development-only (in-memory) data refresh for runtime verification: the deterministic HasData
    /// seed uses fixed dates that quickly become historical (BUG-006). Spread the demo flights into
    /// the near future and keep flight schedules in sync. Never runs against SQL Server / production.
    /// </summary>
    private static async Task RefreshDemoFlightDatesAsync(ApplicationDbContext db, CancellationToken ct)
    {
        var flights = await db.Flights.OrderBy(x => x.FlightId).ToListAsync(ct);
        var schedules = await db.FlightSchedules.ToListAsync(ct);
        var today = DateTime.Today;
        var spreadDays = new[] { 14, 21, 28, 35, 45, 60 };
        for (var i = 0; i < flights.Count; i++)
        {
            var flight = flights[i];
            var target = today.AddDays(spreadDays[i % spreadDays.Length]);
            flight.DepartureDate = target;
            foreach (var schedule in schedules.Where(s => s.FlightId == flight.FlightId))
                schedule.DepartureDate = target;
        }
        await db.SaveChangesAsync(ct);
    }
}
