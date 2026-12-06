using System.Text.Json;
using Microsoft.Playwright;

namespace AirlineReservation.E2E;

/// <summary>
/// axe-core scans (vendored axe.min.js) on public, authenticated and admin pages.
/// Only critical/serious WCAG A/AA violations fail the test; automated scans alone are not a
/// WCAG compliance claim (manual checks are listed in the Phase 15 report).
/// </summary>
[Collection("e2e")]
public class AccessibilityTests(E2EFixture app)
{
    private static readonly string[] PublicPages =
        { "/", "/Account/Login", "/Account/Register", "/Flight/Search", "/Home/About", "/Home/Contact", "/Home/Privacy" };

    private static readonly string[] AuthenticatedPages =
        { "/Profile", "/Booking/MyBookings", "/Admin", "/Admin/Flights", "/Admin/Bookings", "/Admin/Users", "/Admin/CancellationPolicy" };

    [Fact]
    public Task Axe_PublicPages_NoCriticalOrSeriousViolations() => app.RunJourneyAsync(async page =>
    {
        var results = new List<string>();
        foreach (var path in PublicPages)
        {
            await page.GotoAsync(app.BaseUrl + path);
            results.AddRange(await ScanAsync(page, path));
        }
        Assert.True(results.Count == 0, "axe violations:\n" + string.Join("\n", results));
    }, nameof(Axe_PublicPages_NoCriticalOrSeriousViolations));

    [Fact]
    public Task Axe_AuthenticatedAndAdminPages_NoCriticalOrSeriousViolations() => app.RunJourneyAsync(async page =>
    {
        await app.LoginAsync(page);
        var results = new List<string>();
        foreach (var path in AuthenticatedPages)
        {
            await page.GotoAsync(app.BaseUrl + path);
            results.AddRange(await ScanAsync(page, path));
        }
        Assert.True(results.Count == 0, "axe violations:\n" + string.Join("\n", results));
    }, nameof(Axe_AuthenticatedAndAdminPages_NoCriticalOrSeriousViolations));

    private static async Task<List<string>> ScanAsync(IPage page, string path)
    {
        var axePath = Path.Combine(AppContext.BaseDirectory, "Assets", "axe.min.js");
        await page.AddScriptTagAsync(new() { Path = axePath });
        var json = await page.EvaluateAsync<string>(@"async () => {
            const r = await axe.run(document, { runOnly: { type: 'tag', values: ['wcag2a','wcag2aa','wcag21a','wcag21aa','wcag22aa'] } });
            return JSON.stringify(r.violations.map(v => ({ id: v.id, impact: v.impact, help: v.help, nodes: v.nodes.length,
                targets: v.nodes.slice(0, 3).map(n => n.target.join(' ')) })));
        }");
        using var doc = JsonDocument.Parse(json);
        var list = new List<string>();
        foreach (var v in doc.RootElement.EnumerateArray())
        {
            var impact = v.GetProperty("impact").GetString();
            if (impact is not ("critical" or "serious")) continue;
            var targets = string.Join(", ", v.GetProperty("targets").EnumerateArray().Select(t => t.GetString()));
            list.Add($"{path}: {v.GetProperty("id").GetString()} ({impact}) x{v.GetProperty("nodes").GetInt32()} - {v.GetProperty("help").GetString()} [{targets}]");
        }
        return list;
    }
}
