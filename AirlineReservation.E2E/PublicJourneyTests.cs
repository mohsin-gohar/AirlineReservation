using Microsoft.Playwright;

namespace AirlineReservation.E2E;

[Collection("e2e")]
public class PublicJourneyTests(E2EFixture app)
{
    [Fact]
    public Task HomePage_Renders() => app.RunJourneyAsync(async page =>
    {
        await page.GotoAsync(app.BaseUrl + "/");
        await Assertions.Expect(page).ToHaveTitleAsync(new System.Text.RegularExpressions.Regex("SkyPulse"));
        await Assertions.Expect(page.Locator("h1").First).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("nav").First).ToBeVisibleAsync();
    }, nameof(HomePage_Renders));

    [Theory]
    [InlineData("/Home/Privacy")]
    [InlineData("/Home/Contact")]
    [InlineData("/Home/About")]
    public Task InformationalPages_Render(string path) => app.RunJourneyAsync(async page =>
    {
        await page.GotoAsync(app.BaseUrl + path);
        await Assertions.Expect(page.Locator("main").First).ToBeVisibleAsync();
        await Assertions.Expect(page).Not.ToHaveTitleAsync("Page not found");
    }, $"Info_{path}");

    [Fact]
    public Task Registration_Login_Logout() => app.RunJourneyAsync(async page =>
    {
        var email = $"e2e-{Guid.NewGuid():N}@example.com";
        await page.GotoAsync(app.BaseUrl + "/Account/Register");
        await page.FillAsync("#FirstName", "E2E");
        await page.FillAsync("#LastName", "Traveler");
        await page.FillAsync("#Email", email);
        await page.FillAsync("#Password", "Str0ngPass!23");
        await page.Locator("main form button[type=submit]").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
        // Registration auto-signs-in; verify before testing logout/login.
        await Assertions.Expect(page).ToHaveURLAsync(app.BaseUrl + "/");
        await Assertions.Expect(page.Locator("form[action*='Logout'] button")).ToBeVisibleAsync();

        await page.Locator("form[action*='Logout'] button").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
        await page.GotoAsync(app.BaseUrl + "/Account/Login");
        await page.FillAsync("#email", email);
        await page.FillAsync("#password", "Str0ngPass!23");
        await page.Locator("main form button[type=submit]").ClickAsync();
        await page.WaitForURLAsync(new System.Text.RegularExpressions.Regex("^(?!.*/Account/Login).*$"));
        await page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
        await Assertions.Expect(page.Locator("form[action*='Logout'] button")).ToBeVisibleAsync();

        await page.Locator("form[action*='Logout'] button").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
        await Assertions.Expect(page.Locator("a", new() { HasTextString = "Sign in" }).First).ToBeVisibleAsync();
    }, nameof(Registration_Login_Logout));

    [Fact]
    public Task SearchValidation_IdenticalOriginAndDestination_ShowsError() => app.RunJourneyAsync(async page =>
    {
        await page.GotoAsync(app.BaseUrl + "/Flight/Search");
        await page.FillAsync("#OriginText", "New York");
        await page.FillAsync("#DestinationText", "New York");
        await page.Locator("form[action*='Results'] button[type=submit]").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
        await Assertions.Expect(page.GetByText("Origin and destination must differ.")).ToBeVisibleAsync();
    }, nameof(SearchValidation_IdenticalOriginAndDestination_ShowsError));

    [Fact]
    public Task DirectFlightSearch_ShowsResults() => app.RunJourneyAsync(async page =>
    {
        await page.GotoAsync(app.BaseUrl + $"/Flight/Results?OriginCityId=1&DestinationCityId=2&TripType=OneWay&DepartureDate={DateTime.Today:yyyy-MM-dd}&RangeEndDate={DateTime.Today.AddDays(90):yyyy-MM-dd}&Adults=1&SeatClassId=1");
        await Assertions.Expect(page.Locator(".flight-card").First).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator(".flight-card").First).ToContainTextAsync("SkyPulse");
    }, nameof(DirectFlightSearch_ShowsResults));

    [Fact]
    public Task ConnectingFlightSearch_ShowsAtLeastOneConnectingItinerary() => app.RunJourneyAsync(async page =>
    {
        await page.GotoAsync(app.BaseUrl + $"/Flight/Results?OriginCityId=1&DestinationCityId=4&TripType=OneWay&DepartureDate={DateTime.Today:yyyy-MM-dd}&RangeEndDate={DateTime.Today.AddDays(90):yyyy-MM-dd}&Adults=1&SeatClassId=1");
        var stops = await page.Locator(".flight-card .stops").AllInnerTextsAsync();
        Assert.Contains(stops, s => s.Contains("stop", StringComparison.OrdinalIgnoreCase));
    }, nameof(ConnectingFlightSearch_ShowsAtLeastOneConnectingItinerary));

    [Fact]
    public Task BookingStatus_InvalidReference_ShowsMessage() => app.RunJourneyAsync(async page =>
    {
        await app.LoginAsync(page);
        await page.GotoAsync(app.BaseUrl + "/Booking/Status?reference=DOES-NOT-EXIST");
        await Assertions.Expect(page.Locator(".validation-summary-errors, .text-danger").First).ToBeVisibleAsync();
    }, nameof(BookingStatus_InvalidReference_ShowsMessage));
}
