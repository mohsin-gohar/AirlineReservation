using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Microsoft.Playwright;

namespace AirlineReservation.E2E;

/// <summary>
/// Starts the real application once for the whole E2E collection (Development + EF InMemory +
/// sandbox payments + logging notifications, no real email/payment), launches Chromium, and
/// exposes journey helpers with tracing, screenshots and console/network capture on failure.
/// A SQL Server-backed E2E environment would be configured via the app's connection string; none
/// is available in this environment, which is documented in the Phase 14 report.
/// </summary>
public sealed class E2EFixture : IAsyncLifetime
{
    private Process? _app;
    private IPlaywright? _playwright;

    public IBrowser Browser { get; private set; } = null!;
    public string BrowserName { get; private set; } = "chromium";
    public string BaseUrl { get; private set; } = "";
    public string RepoRoot { get; private set; } = "";

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AirlineReservation.csproj"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    public async Task InitializeAsync()
    {
        RepoRoot = FindRepoRoot();
        var port = FreePort();
        BaseUrl = $"http://127.0.0.1:{port}";

        var psi = new ProcessStartInfo("dotnet",
            $"run --project AirlineReservation.csproj --no-build --urls {BaseUrl}")
        {
            WorkingDirectory = RepoRoot,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        psi.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
        psi.Environment["ASPNETCORE_URLS"] = BaseUrl;
        psi.Environment["Database__Provider"] = "InMemory";
        _app = Process.Start(psi) ?? throw new InvalidOperationException("Could not start the application.");
        _ = _app.StandardOutput.ReadToEndAsync();
        _ = _app.StandardError.ReadToEndAsync();

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        var live = false;
        for (var i = 0; i < 180 && !live; i++)
        {
            try { live = (await http.GetAsync(BaseUrl + "/health/live")).IsSuccessStatusCode; }
            catch { /* not up yet */ }
            if (!live) await Task.Delay(1000);
        }
        if (!live) throw new TimeoutException($"Application did not become live at {BaseUrl}.");
        // DbInitializer seeds and refreshes demo flights just after startup.
        await Task.Delay(4000);

        _playwright = await Playwright.CreateAsync();
        // E2E_BROWSER selects chromium (default), firefox or webkit without duplicating tests.
        BrowserName = (Environment.GetEnvironmentVariable("E2E_BROWSER") ?? "chromium").Trim().ToLowerInvariant();
        Browser = BrowserName switch
        {
            "firefox" => await _playwright.Firefox.LaunchAsync(new() { Headless = true }),
            "webkit" => await _playwright.Webkit.LaunchAsync(new() { Headless = true }),
            _ => await _playwright.Chromium.LaunchAsync(new() { Headless = true })
        };
    }

    public async Task DisposeAsync()
    {
        if (Browser is not null) await Browser.CloseAsync();
        _playwright?.Dispose();
        if (_app is { HasExited: false }) _app.Kill(entireProcessTree: true);
    }

    public async Task RunJourneyAsync(Func<IPage, Task> journey, string name, int width = 1440, int height = 900)
    {
        await using var context = await Browser.NewContextAsync(new() { ViewportSize = new() { Width = width, Height = height } });
        await context.Tracing.StartAsync(new() { Screenshots = true, Snapshots = true, Sources = false });
        var page = await context.NewPageAsync();
        page.SetDefaultTimeout(60000);
        page.SetDefaultNavigationTimeout(60000);
        var consoleErrors = new List<string>();
        var failedRequests = new List<string>();
        page.Console += (_, msg) => { if (msg.Type == "error") consoleErrors.Add(msg.Text); };
        page.RequestFailed += (_, req) => failedRequests.Add($"{req.Method} {req.Url} {req.Failure}");
        var succeeded = false;
        try
        {
            await journey(page);
            succeeded = true;
        }
        catch (Exception ex)
        {
            var dir = Path.Combine(RepoRoot, "docs", "audit", "evidence", "phase14");
            Directory.CreateDirectory(dir);
            var safe = string.Join('_', name.Split(Path.GetInvalidFileNameChars()));
            await page.ScreenshotAsync(new() { Path = Path.Combine(dir, $"{safe}-failure.png"), FullPage = true });
            await context.Tracing.StopAsync(new() { Path = Path.Combine(dir, $"{safe}-trace.zip") });
            throw new Xunit.Sdk.XunitException(
                $"{name} failed: {ex.GetType().Name}: {ex.Message}\nURL: {page.Url}\nConsole errors: [{string.Join(" | ", consoleErrors)}]\nFailed requests: [{string.Join(" | ", failedRequests)}]");
        }
        finally
        {
            if (succeeded) await context.Tracing.StopAsync();
        }
    }

    public string ResultsUrl(DateTime today) =>
        $"/Flight/Results?OriginCityId=1&DestinationCityId=2&TripType=OneWay&DepartureDate={today:yyyy-MM-dd}&RangeEndDate={today.AddDays(90):yyyy-MM-dd}&Adults=1&SeatClassId=1";

    /// <summary>Books the first result through the real UI and returns the confirmation reference.</summary>
    public async Task<string> BookFirstResultAsync(IPage page)
    {
        await page.GotoAsync(BaseUrl + ResultsUrl(DateTime.Today));
        await page.Locator(".flight-card a", new() { HasTextString = "Select flight" }).First.ClickAsync();
        await page.WaitForURLAsync("**/Booking/Create**");
        await page.FillAsync("input[name='Item1.Passengers[0].FirstName']", "Ada");
        await page.FillAsync("input[name='Item1.Passengers[0].LastName']", "Lovelace");
        await page.FillAsync("input[name='Item1.EmergencyContactName']", "Grace Hopper");
        await page.FillAsync("input[name='Item1.EmergencyContactPhone']", "+1 555 0100");
        await page.ClickAsync("button:has-text('Continue to review')");
        await page.WaitForURLAsync("**/Booking/TicketOptions**");
        await page.ClickAsync("button:has-text('Confirm purchase')");
        await page.WaitForURLAsync("**/Booking/Status/**");
        var body = await page.Locator("body").InnerTextAsync();
        var match = System.Text.RegularExpressions.Regex.Match(body, "AW-[0-9A-F]{24}");
        if (!match.Success)
            throw new Xunit.Sdk.XunitException("Booking reference not found on the status page.");
        return match.Value;
    }

    public async Task LoginAsync(IPage page, string email = "demo@example.com", string password = "ChangeMe123!")
    {
        await page.GotoAsync(BaseUrl + "/Account/Login");
        await page.FillAsync("#email", email);
        await page.FillAsync("#password", password);
        await page.ClickAsync("main form button[type=submit]");
        // Wait for the redirect itself; NetworkIdle can resolve before the POST navigation starts
        // (observed as a cancelled login POST on WebKit).
        await page.WaitForURLAsync(new System.Text.RegularExpressions.Regex("^(?!.*/Account/Login).*$"));
        await page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
    }
}

[CollectionDefinition("e2e")]
public class E2ECollection : ICollectionFixture<E2EFixture> { }
