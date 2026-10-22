using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace AirlineReservation.Tests;

public class BookingFlowTests(TestAppFactory factory) : IClassFixture<TestAppFactory>
{
    [Fact]
    public async Task Member_can_purchase_a_ticket_end_to_end()
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        await SignInAsync(client);

        // Step 2: passenger details. The old tuple view model broke the tag helpers
        // here, so asserting on the generated input names guards against regressions.
        using var create = await client.GetAsync("/Booking/Create?flightId=1&adults=1");
        Assert.Equal(HttpStatusCode.OK, create.StatusCode);
        var createHtml = await create.Content.ReadAsStringAsync();
        Assert.Contains("Request.Passengers[0].FirstName", createHtml);
        Assert.Contains("traveling?", createHtml);

        var passengerForm = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = Html.AntiforgeryToken(createHtml),
            ["Request.FlightId"] = "1",
            ["Request.NumberOfAdults"] = "1",
            ["Request.NumberOfChildren"] = "0",
            ["Request.NumberOfSeniors"] = "0",
            ["Request.Passengers[0].FirstName"] = "Test",
            ["Request.Passengers[0].LastName"] = "Traveler",
            ["Request.Passengers[0].PassengerType"] = "Adult",
            ["Request.EmergencyContactName"] = "Emergency Contact"
        };
        using var details = await client.PostAsync("/Booking/PassengerDetails", new FormUrlEncodedContent(passengerForm));
        Assert.Equal(HttpStatusCode.Redirect, details.StatusCode);
        Assert.Equal("/Booking/TicketOptions", details.Headers.Location!.ToString());

        // Step 3: review and purchase.
        using var options = await client.GetAsync("/Booking/TicketOptions");
        Assert.Equal(HttpStatusCode.OK, options.StatusCode);
        var optionsHtml = await options.Content.ReadAsStringAsync();
        Assert.Contains("Test Traveler", optionsHtml);

        var buyForm = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = Html.AntiforgeryToken(optionsHtml),
            ["creditCardNumber"] = "4242 4242 4242 4242"
        };
        using var buy = await client.PostAsync("/Booking/Buy", new FormUrlEncodedContent(buyForm));
        Assert.Equal(HttpStatusCode.Redirect, buy.StatusCode);
        var location = buy.Headers.Location!.ToString();
        Assert.StartsWith("/Booking/Status/", location);

        // Step 4: e-ticket page.
        using var status = await client.GetAsync(location);
        Assert.Equal(HttpStatusCode.OK, status.StatusCode);
        var statusHtml = await status.Content.ReadAsStringAsync();
        Assert.Contains("Confirmation number", statusHtml);
        Assert.Contains("AW-", statusHtml);
    }

    [Fact]
    public async Task Purchase_requires_a_card_number()
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        await SignInAsync(client);
        var createHtml = await client.GetStringAsync("/Booking/Create?flightId=2&adults=1");
        var passengerForm = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = Html.AntiforgeryToken(createHtml),
            ["Request.FlightId"] = "2",
            ["Request.NumberOfAdults"] = "1",
            ["Request.NumberOfChildren"] = "0",
            ["Request.NumberOfSeniors"] = "0",
            ["Request.Passengers[0].FirstName"] = "No",
            ["Request.Passengers[0].LastName"] = "Card",
            ["Request.Passengers[0].PassengerType"] = "Adult"
        };
        using var details = await client.PostAsync("/Booking/PassengerDetails", new FormUrlEncodedContent(passengerForm));
        Assert.Equal(HttpStatusCode.Redirect, details.StatusCode);

        var optionsHtml = await client.GetStringAsync("/Booking/TicketOptions");
        var buy = await client.PostAsync("/Booking/Buy", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = Html.AntiforgeryToken(optionsHtml),
            ["creditCardNumber"] = ""
        }));
        Assert.Equal(HttpStatusCode.Redirect, buy.StatusCode);
        Assert.Equal("/Booking/TicketOptions", buy.Headers.Location!.ToString());
    }

    private static async Task SignInAsync(HttpClient client)
    {
        var loginHtml = await client.GetStringAsync("/Account/Login");
        var form = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = Html.AntiforgeryToken(loginHtml),
            ["email"] = "demo@example.com",
            ["password"] = "ChangeMe123!"
        };
        using var response = await client.PostAsync("/Account/Login", new FormUrlEncodedContent(form));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }
}
