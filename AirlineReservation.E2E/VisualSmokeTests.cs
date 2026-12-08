using System.Text.Json;
using Microsoft.Playwright;

namespace AirlineReservation.E2E;

/// <summary>
/// Page-inventory layout smoke: every implemented page is loaded at each target viewport and
/// checked for page-level horizontal overflow, broken local images, empty rendering and JS
/// console errors. Purely visual pixel judgement is NOT performed here (no image input), so this
/// verifies measurable layout properties rather than aesthetics.
/// </summary>
[Collection("e2e")]
public class VisualSmokeTests(E2EFixture app)
{
    private static readonly string[] PublicPages =
    {
        "/", "/Flight/Search", "/Flight/Status", "/Flight/Details/1",
        "/Account/Login", "/Account/Register", "/Home/About", "/Home/Contact", "/Home/Privacy",
        "/Home/Destinations", "/Home/Offers"
    };

    private static readonly string[] AuthenticatedPages =
    {
        "/Profile", "/Profile/Edit", "/Booking/MyBookings", "/Booking/CheckIn", "/Booking/Status",
        "/Home/Dashboard", "/Booking/Create?flightId=1"
    };

    private static readonly string[] AdminPages =
    {
        "/Admin", "/Admin/Flights", "/Admin/Flights/Create", "/Admin/Flights/Edit/1", "/Admin/Bookings", "/Admin/Users",
        "/Admin/CancellationPolicy", "/Admin/CancellationPolicy/Create", "/Admin/Reports"
    };

    [Theory]
    [InlineData(360, 800)]
    [InlineData(390, 844)]
    [InlineData(768, 1024)]
    [InlineData(1024, 768)]
    [InlineData(1280, 800)]
    [InlineData(1440, 900)]
    [InlineData(1920, 1080)]
    public Task EveryPage_HasNoPageOverflowBrokenImagesOrJsErrors(int width, int height) =>
        app.RunJourneyAsync(async page =>
        {
            var records = new List<object>();
            var jsErrors = new List<string>();
            page.Console += (_, msg) =>
            {
                // External font/image hosts are blocked in the sandbox; those are network noise, not JS errors.
                if (msg.Type == "error" && !msg.Text.Contains("Failed to load resource", StringComparison.OrdinalIgnoreCase))
                    jsErrors.Add(msg.Text);
            };

            async Task CheckAsync(string path)
            {
                var response = await page.GotoAsync(app.BaseUrl + path);
                await page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
                var status = response?.Status ?? 0;
                var m = await page.EvaluateAsync<JsonElement>(@"() => {
                    const brokenLocalImages = [...document.images]
                        .filter(i => i.complete && i.naturalWidth === 0 && i.src.startsWith(location.origin))
                        .map(i => i.getAttribute('src'));
                    const cw = document.documentElement.clientWidth;
                    const navWidths = (() => {
                        const w = s => { const e = document.querySelector(s); return e ? Math.round(e.getBoundingClientRect().width) : null; };
                        return {
                            brand: w('.brand'), menu: w('.nav-menu'), links: w('.nav-links'), auth: w('.nav-auth'),
                            items: [...document.querySelectorAll('.nav-links > li')].map(li => ({ t: (li.innerText || '').trim().slice(0, 18), w: Math.round(li.getBoundingClientRect().width) })),
                            authButtons: [...document.querySelectorAll('.nav-auth > *')].map(e => ({ t: (e.innerText || '').trim().slice(0, 18), w: Math.round(e.getBoundingClientRect().width) }))
                        };
                    })();
                    const offenders = [...document.querySelectorAll('body *')]
                        .map(el => ({ el, r: el.getBoundingClientRect() }))
                        .filter(x => x.r.width > 0 && (x.r.right > cw + 1 || x.r.left < -1))
                        .sort((a, b) => b.r.right - a.r.right)
                        .slice(0, 15)
                        .map(x => ({
                            tag: x.el.tagName.toLowerCase(),
                            id: x.el.id || null,
                            cls: (x.el.getAttribute('class') || '').slice(0, 80),
                            left: Math.round(x.r.left),
                            right: Math.round(x.r.right),
                            width: Math.round(x.r.width),
                            pos: getComputedStyle(x.el).position
                        }));
                    return {
                        overflow: document.documentElement.scrollWidth - window.innerWidth,
                        textLength: document.body.innerText.trim().length,
                        brokenLocalImages: brokenLocalImages,
                        offenders: offenders,
                        navWidths: navWidths,
                        title: document.title
                    };
                }");
                var broken = m.GetProperty("brokenLocalImages").EnumerateArray().Select(x => x.GetString()).ToList();
                var offenders = m.GetProperty("offenders").GetRawText();
                var navWidths = m.GetProperty("navWidths").GetRawText();
                records.Add(new
                {
                    path,
                    status,
                    overflow = m.GetProperty("overflow").GetInt32(),
                    textLength = m.GetProperty("textLength").GetInt32(),
                    brokenLocalImages = broken,
                    offenders = JsonSerializer.Deserialize<JsonElement>(offenders)
                });
                Assert.True(status is 200 or 302, $"{path} at {width}px returned HTTP {status}.");
                if (path != "/Account/Login")
                    Assert.DoesNotContain("/Account/Login", page.Url); // an auth redirect is not a rendered page
                Assert.True(m.GetProperty("overflow").GetInt32() <= 1, $"{path} overflows horizontally by {m.GetProperty("overflow").GetInt32()}px at {width}px. Offenders: {offenders} Nav: {navWidths}");
                Assert.True(m.GetProperty("textLength").GetInt32() > 50, $"{path} rendered no meaningful content at {width}px.");
                Assert.True(broken.Count == 0, $"{path} has broken local images at {width}px: {string.Join(", ", broken)}");
            }

            foreach (var p in PublicPages) await CheckAsync(p);
            await app.LoginAsync(page);
            foreach (var p in AuthenticatedPages) await CheckAsync(p);
            foreach (var p in AdminPages) await CheckAsync(p);

            var dir = Path.Combine(app.RepoRoot, "docs", "audit", "evidence", "ui-final-audit");
            Directory.CreateDirectory(dir);
            await File.WriteAllTextAsync(Path.Combine(dir, $"layout-{app.BrowserName}-{width}.json"),
                JsonSerializer.Serialize(records, new JsonSerializerOptions { WriteIndented = true }));

            Assert.True(jsErrors.Count == 0, $"JavaScript console errors at {width}px:\n{string.Join("\n", jsErrors)}");
        }, $"VisualSmoke_{width}x{height}", width, height);
}
