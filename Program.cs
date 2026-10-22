using System.Text;
using System.Threading.RateLimiting;
using AirlineReservation.Data;
using AirlineReservation.Models;
using AirlineReservation.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------------------
// MVC + authorization
// ---------------------------------------------------------------------------
builder.Services.AddControllersWithViews(options =>
{
    // Navigation properties and other non-posted members are populated from the
    // database; do not treat non-nullable reference types as implicitly required.
    options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
});
builder.Services.AddAuthorization();

// ---------------------------------------------------------------------------
// Database. SQL Server is the production default; SQLite is supported for
// local development and automated tests (Database:Provider=Sqlite).
// ---------------------------------------------------------------------------
var databaseProvider = builder.Configuration["Database:Provider"] ?? "SqlServer";
if (databaseProvider.Equals("Sqlite", StringComparison.OrdinalIgnoreCase))
{
    var sqliteConnection = builder.Configuration.GetConnectionString("Sqlite") ?? "Data Source=airline.db";
    builder.Services.AddDbContext<ApplicationDbContext>(options => options.UseSqlite(sqliteConnection));
}
else
{
    var sqlServerConnection = builder.Configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("ConnectionStrings:DefaultConnection is not configured.");
    builder.Services.AddDbContext<ApplicationDbContext>(options => options.UseSqlServer(sqlServerConnection));
}

// ---------------------------------------------------------------------------
// Session (used by the MVC portal) and password hashing.
// ---------------------------------------------------------------------------
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromHours(2);
    options.Cookie.Name = ".SkyPulse.Session";
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
});

builder.Services.AddScoped<ReservationService>();
builder.Services.AddHostedService<ReservationBackgroundService>();
builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();

// ---------------------------------------------------------------------------
// JWT bearer authentication for the REST API.
// ---------------------------------------------------------------------------
var jwtSection = builder.Configuration.GetSection("Jwt");
var jwtKey = jwtSection["Key"];
var jwtIssuer = jwtSection["Issuer"] ?? "SkyPulse";
var jwtAudience = jwtSection["Audience"] ?? "SkyPulseApi";
if (string.IsNullOrWhiteSpace(jwtKey) || Encoding.UTF8.GetByteCount(jwtKey) < 32)
{
    if (builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing"))
    {
        // Local-only fallback so `dotnet run` works out of the box. Production
        // deployments must supply Jwt:Key (environment variable or secret store).
        jwtKey = "skypulse-development-signing-key-change-me-1234567890";
        // Keep the token generator reading the same resolved key.
        builder.Configuration["Jwt:Key"] = jwtKey;
    }
    else
    {
        throw new InvalidOperationException("Jwt:Key must be configured with at least 32 characters outside Development.");
    }
}

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtIssuer,
            ValidateAudience = true,
            ValidAudience = jwtAudience,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });

// ---------------------------------------------------------------------------
// Throttle credential endpoints to slow down brute-force attacks.
// ---------------------------------------------------------------------------
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true
        }));
});

var app = builder.Build();

// ---------------------------------------------------------------------------
// Startup database initialisation (migrations + demo account upgrade).
// ---------------------------------------------------------------------------
if (app.Configuration.GetValue("Database:ApplyMigrationsOnStartup", true))
{
    const int maxAttempts = 5;
    for (var attempt = 1; ; attempt++)
    {
        try
        {
            await DbInitializer.InitializeAsync(app.Services, app.Logger);
            break;
        }
        catch (Exception ex) when (attempt < maxAttempts)
        {
            app.Logger.LogWarning(ex, "Database initialisation attempt {Attempt}/{Max} failed. Retrying...", attempt, maxAttempts);
            await Task.Delay(TimeSpan.FromSeconds(attempt * 2));
        }
    }
}

// ---------------------------------------------------------------------------
// HTTP pipeline
// ---------------------------------------------------------------------------
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/Home/Error", "?statusCode={0}");
app.UseHttpsRedirection();

// Baseline security headers for every response.
app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    headers["X-Content-Type-Options"] = "nosniff";
    headers["X-Frame-Options"] = "DENY";
    headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    headers["Permissions-Policy"] = "geolocation=(), microphone=(), camera=()";
    await next();
});

app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseSession();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapControllerRoute("areas", "{area:exists}/{controller=Dashboard}/{action=Index}/{id?}");
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
app.MapGet("/health", (ApplicationDbContext db) => Results.Ok(new { status = "ok", database = db.Database.ProviderName })).AllowAnonymous();

app.Run();

/// <summary>Exposed so integration tests can boot the application with WebApplicationFactory.</summary>
public partial class Program;
