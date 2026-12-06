using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace AirlineReservation.E2E;

[Collection("e2e")]
public class BookingJourneyTests(E2EFixture app)
{
    private static string ResultsUrl(DateTime today) =>
        $"/Flight/Results?OriginCityId=1&DestinationCityId=2&TripType=OneWay&DepartureDate={today:yyyy-MM-dd}&RangeEndDate={today.AddDays(90):yyyy-MM-dd}&Adults=1&SeatClassId=1";

    private static async Task ContinueToReviewAsync(IPage page)
    {
        await page.ClickAsync("button:has-text('Continue to review')");
        await page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
        if (page.Url.Contains("/Booking/Passenger"))
        {
            var errors = await page.Locator(".validation-summary-errors, .field-validation-error, .text-danger").AllInnerTextsAsync();
            var mainText = (await page.Locator("main").InnerTextAsync()).Replace("\n", " ");
            throw new Xunit.Sdk.XunitException($"PassengerDetails did not advance. URL={page.Url}. Title={await page.TitleAsync()}. Validation: {string.Join(" | ", errors)}. Main: {mainText[..Math.Min(700, mainText.Length)]}");
        }
        await page.WaitForURLAsync("**/Booking/TicketOptions**");
    }

    private static async Task SearchAsync(IPage page, E2EFixture app)
    {
        await page.GotoAsync(app.BaseUrl + ResultsUrl(DateTime.Today));
        await Assertions.Expect(page.Locator(".flight-card").First).ToBeVisibleAsync();
    }

    [Fact]
    public Task CompleteBookingJourney_PersistsConfirmation() => app.RunJourneyAsync(async page =>
    {
        await app.LoginAsync(page);
        await SearchAsync(page, app);
        await page.Locator(".flight-card a", new() { HasTextString = "Select flight" }).First.ClickAsync();
        await page.WaitForURLAsync("**/Booking/Create**");

        await page.FillAsync("input[name='Item1.Passengers[0].FirstName']", "Ada");
        await page.FillAsync("input[name='Item1.Passengers[0].LastName']", "Lovelace");
        await page.FillAsync("input[name='Item1.EmergencyContactName']", "Grace Hopper");
        await page.FillAsync("input[name='Item1.EmergencyContactPhone']", "+1 555 0100");
        await ContinueToReviewAsync(page);

        await Assertions.Expect(page.Locator("body")).ToContainTextAsync("Confirm purchase");
        await page.ClickAsync("button:has-text('Confirm purchase')");
        await page.WaitForURLAsync("**/Booking/Status/**");

        var body = await page.Locator("body").InnerTextAsync();
        var reference = Regex.Match(body, "AW-[0-9A-F]{24}").Value;
        Assert.False(string.IsNullOrEmpty(reference), $"Confirmation reference not found on status page. Body: {body[..Math.Min(500, body.Length)]}");
        await Assertions.Expect(page.Locator("body")).ToContainTextAsync("Total");
        await Assertions.Expect(page.Locator("body")).ToContainTextAsync("Economy");

        // Persisted state is verified through the application's own lookup, not just the redirect.
        await page.GotoAsync(app.BaseUrl + $"/Booking/Status?reference={reference}");
        await Assertions.Expect(page.Locator("body")).ToContainTextAsync(reference);

        await page.GotoAsync(app.BaseUrl + "/Booking/MyBookings");
        await Assertions.Expect(page.Locator("body")).ToContainTextAsync(reference);
    }, nameof(CompleteBookingJourney_PersistsConfirmation));

    [Fact]
    public Task PassengerDetails_InvalidPassenger_ReturnsFormWithErrors() => app.RunJourneyAsync(async page =>
    {
        await app.LoginAsync(page);
        await SearchAsync(page, app);
        await page.Locator(".flight-card a", new() { HasTextString = "Select flight" }).First.ClickAsync();
        await page.WaitForURLAsync("**/Booking/Create**");
        // Leave required names empty and submit.
        await page.ClickAsync("button:has-text('Continue to review')");
        await page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
        await Assertions.Expect(page.Locator(".validation-summary-errors, .text-danger").First).ToBeVisibleAsync();
        await Assertions.Expect(page).ToHaveURLAsync(new Regex("/Booking/Create"));
    }, nameof(PassengerDetails_InvalidPassenger_ReturnsFormWithErrors));

    [Fact]
    public Task BookingDraft_SurvivesTicketOptionsAndEmergencyContact() => app.RunJourneyAsync(async page =>
    {
        await app.LoginAsync(page);
        await SearchAsync(page, app);
        await page.Locator(".flight-card a", new() { HasTextString = "Select flight" }).First.ClickAsync();
        await page.WaitForURLAsync("**/Booking/Create**");
        await page.FillAsync("input[name='Item1.Passengers[0].FirstName']", "Alan");
        await page.FillAsync("input[name='Item1.Passengers[0].LastName']", "Turing");
        await page.FillAsync("input[name='Item1.EmergencyContactName']", "Katherine Johnson");
        await page.FillAsync("input[name='Item1.EmergencyContactPhone']", "+1 555 0199");
        await ContinueToReviewAsync(page);

        // The draft (emergency contact + idempotency context) is carried into the final review step.
        await Assertions.Expect(page.Locator("input[name='Item1.EmergencyContactName']").First).ToHaveValueAsync("Katherine Johnson");
        await Assertions.Expect(page.Locator("input[name='Item1.IdempotencyKey']").First).Not.ToHaveValueAsync("");
    }, nameof(BookingDraft_SurvivesTicketOptionsAndEmergencyContact));
}
