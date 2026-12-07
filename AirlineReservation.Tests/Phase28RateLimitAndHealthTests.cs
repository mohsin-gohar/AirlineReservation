using System.Reflection;
using AirlineReservation.Controllers;
using Microsoft.AspNetCore.RateLimiting;

namespace AirlineReservation.Tests;

// Phase 28 - the named limiter must actually be ATTACHED to endpoints (registering it is not
// protection) and the middleware must be ordered after routing. Live HTTP limit enforcement
// requires a test host (not available offline); metadata wiring is asserted here instead.
public class Phase28RateLimitAndHealthTests
{
    private static IEnumerable<MethodInfo> Actions(Type controller) => controller
        .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
        .Where(m => m.GetCustomAttributes().Any(a => a.GetType().Name is "HttpGetAttribute" or "HttpPostAttribute" or "HttpPutAttribute" or "HttpDeleteAttribute"));

    private static bool HasLimiter(MethodInfo m) =>
        m.GetCustomAttributes<EnableRateLimitingAttribute>().Any(a => a.PolicyName == "public-lookup");

    [Theory]
    [InlineData(typeof(AuthController), "Login")]
    [InlineData(typeof(AuthController), "Register")]
    [InlineData(typeof(AccountController), "Login")]
    [InlineData(typeof(AccountController), "Register")]
    [InlineData(typeof(CityController), "Resolve")]
    [InlineData(typeof(CityController), "Nearest")]
    [InlineData(typeof(FlightSearchController), "Search")]
    [InlineData(typeof(FlightSearchController), "Details")]
    public void PublicLookupEndpoints_AreProtectedByTheNamedLimiter(Type controller, string action)
    {
        var method = Actions(controller).Single(m => m.Name == action);
        Assert.True(HasLimiter(method), $"{controller.Name}.{action} must be limited by 'public-lookup'.");
    }

    [Fact]
    public void BookingStatusLookup_IsProtected()
    {
        var method = typeof(BookingController).GetMethod(nameof(BookingController.Status))!;
        Assert.True(HasLimiter(method));
    }

    [Fact]
    public void MiddlewareOrder_RateLimiterRunsAfterRouting()
    {
        var program = File.ReadAllText(FindProgram());
        var routing = program.IndexOf("app.UseRouting();", StringComparison.Ordinal);
        var limiter = program.IndexOf("app.UseRateLimiter();", StringComparison.Ordinal);
        Assert.True(routing >= 0 && limiter > routing, "UseRateLimiter must appear after UseRouting.");
    }

    [Fact]
    public void HealthEndpoints_AreMappedWithoutSecrets()
    {
        var program = File.ReadAllText(FindProgram());
        Assert.Contains("/health/live", program);
        Assert.Contains("/health/ready", program);
        Assert.DoesNotContain("connectionString", program, StringComparison.OrdinalIgnoreCase);
    }

    private static string FindProgram()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Program.cs"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, "Program.cs");
    }
}
