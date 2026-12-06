using Microsoft.Playwright;

namespace AirlineReservation.E2E;

[Collection("e2e")]
public class AdminJourneyTests(E2EFixture app)
{
    [Fact]
    public Task AnonymousUser_CannotAccessAdmin() => app.RunJourneyAsync(async page =>
    {
        await page.GotoAsync(app.BaseUrl + "/Admin");
        await Assertions.Expect(page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/Account/Login"));
    }, nameof(AnonymousUser_CannotAccessAdmin));

    [Fact]
    public Task AdminDashboard_AndManagementPages_Render() => app.RunJourneyAsync(async page =>
    {
        await app.LoginAsync(page);
        await page.GotoAsync(app.BaseUrl + "/Admin");
        await Assertions.Expect(page.Locator("h1")).ToContainTextAsync("Admin Dashboard");
        await Assertions.Expect(page.Locator(".kpi").First).ToBeVisibleAsync();

        foreach (var path in new[] { "/Admin/Flights", "/Admin/Bookings", "/Admin/Users", "/Admin/CancellationPolicy", "/Admin/Reports" })
        {
            await page.GotoAsync(app.BaseUrl + path);
            await Assertions.Expect(page.Locator("main").First).ToBeVisibleAsync();
            await Assertions.Expect(page).Not.ToHaveTitleAsync("Page not found");
        }
    }, nameof(AdminDashboard_AndManagementPages_Render));

    [Fact]
    public Task AdminFlight_InvalidInput_ShowsValidation() => app.RunJourneyAsync(async page =>
    {
        await app.LoginAsync(page);
        await page.GotoAsync(app.BaseUrl + "/Admin/Flights/Create");
        await page.FillAsync("#FlightNumber", "AR-E2E-INVALID");
        await page.FillAsync("#TicketPrice", "0");
        await page.ClickAsync("form button:has-text('Save flight')");
        await page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
        await Assertions.Expect(page.Locator(".text-danger, .validation-summary-errors").First).ToBeVisibleAsync();
        await Assertions.Expect(page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/Admin/Flights/Create"));
    }, nameof(AdminFlight_InvalidInput_ShowsValidation));
}
