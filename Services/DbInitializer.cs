using AirlineReservation.Data;
using AirlineReservation.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Services;

/// <summary>
/// Runs once at startup: applies the database schema (EF Core migrations for
/// SQL Server, EnsureCreated for the SQLite dev/test provider) and upgrades the
/// seeded demo account so its password is stored as a hash. Both operations are
/// idempotent and safe to run on every boot.
/// </summary>
public static class DbInitializer
{
    public static async Task InitializeAsync(IServiceProvider services, ILogger logger, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        if (db.Database.IsSqlite())
        {
            await db.Database.EnsureCreatedAsync(ct);
        }
        else
        {
            await db.Database.MigrateAsync(ct);
        }

        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
        var demo = await db.Users.FirstOrDefaultAsync(x => x.Email == "demo@example.com", ct);
        if (demo is not null && string.IsNullOrEmpty(demo.PasswordHash))
        {
            // Legacy databases seeded the demo password in plain text. Hash it once
            // so both the MVC session login and the JWT API accept the same credentials.
            demo.PasswordHash = hasher.HashPassword(demo, demo.Password);
            demo.Password = string.Empty;
            await db.SaveChangesAsync(ct);
            logger.LogInformation("Demo account password was hashed for secure login.");
        }
    }
}

