using System.Text.Json;
using Microsoft.Playwright;

namespace AirlineReservation.E2E;

/// <summary>
/// axe-core scans (vendored axe.min.js) on public, authenticated and admin pages.
/// Only critical/serious WCAG A/AA violations fail the test; every violation (including
/// moderate/minor) is written to docs/audit/evidence/phase15 for the page-by-page record.
/// Automated scans alone are not a WCAG compliance claim.
/// </summary>
[Collection("e2e")]
public class AccessibilityTests(E2EFixture app)
{
    private static readonly string[] PublicPages =
        { "/", "/Account/Login", "/Account/Register", "/Flight/Search", "/Home/About", "/Home/Contact", "/Home/Privacy" };

    private static readonly string[] AuthenticatedPages =
        { "/Profile", "/Booking/MyBookings", "/Admin", "/Admin/Flights", "/Admin/Bookings", "/Admin/Users", "/Admin/CancellationPolicy" };

    private sealed record AxeViolation(string Page, string Id, string? Impact, int Nodes, string Help, string Targets);

    [Fact]
    public Task Axe_PublicPages_NoCriticalOrSeriousViolations() => app.RunJourneyAsync(async page =>
    {
        var all = new List<AxeViolation>();
        foreach (var path in PublicPages)
        {
            await page.GotoAsync(app.BaseUrl + path);
            all.AddRange(await ScanAsync(page, path));
        }
        WriteEvidence(nameof(Axe_PublicPages_NoCriticalOrSeriousViolations), all);
        AssertNoCriticalOrSerious(all);
    }, nameof(Axe_PublicPages_NoCriticalOrSeriousViolations));

    [Fact]
    public Task Axe_AuthenticatedAndAdminPages_NoCriticalOrSeriousViolations() => app.RunJourneyAsync(async page =>
    {
        await app.LoginAsync(page);
        var all = new List<AxeViolation>();
        foreach (var path in AuthenticatedPages)
        {
            await page.GotoAsync(app.BaseUrl + path);
            all.AddRange(await ScanAsync(page, path));
        }
        WriteEvidence(nameof(Axe_AuthenticatedAndAdminPages_NoCriticalOrSeriousViolations), all);
        AssertNoCriticalOrSerious(all);
    }, nameof(Axe_AuthenticatedAndAdminPages_NoCriticalOrSeriousViolations));

    private static void AssertNoCriticalOrSerious(List<AxeViolation> all)
    {
        var blocking = all.Where(v => v.Impact is "critical" or "serious").ToList();
        Assert.True(blocking.Count == 0,
            "axe critical/serious violations:\n" + string.Join("\n", blocking.Select(v => $"{v.Page}: {v.Id} ({v.Impact}) x{v.Nodes} - {v.Help} [{v.Targets}]")));
    }

    private void WriteEvidence(string test, List<AxeViolation> all)
    {
        var dir = Path.Combine(app.RepoRoot, "docs", "audit", "evidence", "phase15");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, $"axe-{app.BrowserName}-{test}.json");
        File.WriteAllText(file, JsonSerializer.Serialize(all, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static async Task<List<AxeViolation>> ScanAsync(IPage page, string path)
    {
        var axePath = Path.Combine(AppContext.BaseDirectory, "Assets", "axe.min.js");
        await page.AddScriptTagAsync(new() { Path = axePath });
        var json = await page.EvaluateAsync<string>(@"async () => {
            const r = await axe.run(document, { runOnly: { type: 'tag', values: ['wcag2a','wcag2aa','wcag21a','wcag21aa','wcag22aa'] } });
            return JSON.stringify(r.violations.map(v => ({ id: v.id, impact: v.impact, help: v.help, nodes: v.nodes.length,
                targets: v.nodes.slice(0, 3).map(n => (n.target.join(' ') + ' [' + (n.html || '') + ']')) })));
        }");
        using var doc = JsonDocument.Parse(json);
        var list = new List<AxeViolation>();
        foreach (var v in doc.RootElement.EnumerateArray())
        {
            list.Add(new AxeViolation(
                path,
                v.GetProperty("id").GetString() ?? "",
                v.GetProperty("impact").GetString(),
                v.GetProperty("nodes").GetInt32(),
                v.GetProperty("help").GetString() ?? "",
                string.Join(", ", v.GetProperty("targets").EnumerateArray().Select(t => t.GetString()))));
        }
        return list;
    }
}
