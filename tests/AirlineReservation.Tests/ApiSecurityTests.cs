using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Xunit;

namespace AirlineReservation.Tests;

public class ApiSecurityTests(TestAppFactory factory) : IClassFixture<TestAppFactory>
{
    [Fact]
    public async Task Profile_requires_a_bearer_token()
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/api/profile");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_returns_a_token_and_profile_never_leaks_credentials()
    {
        using var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new { email = "demo@example.com", password = "ChangeMe123!" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var token = await login.Content.ReadFromJsonAsync<TokenPayload>();
        Assert.NotNull(token);
        Assert.False(string.IsNullOrWhiteSpace(token!.Token));

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
        var profile = await client.GetAsync("/api/profile");
        Assert.Equal(HttpStatusCode.OK, profile.StatusCode);
        var json = await profile.Content.ReadAsStringAsync();
        Assert.DoesNotContain("passwordHash", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"password\"", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Payment_endpoints_are_admin_only()
    {
        using var anonymous = factory.CreateClient();
        var unauthenticated = await anonymous.PostAsJsonAsync("/api/payments/charge", new
        {
            bookingId = 1,
            amount = 10m,
            creditCardNumber = "4242424242424242"
        });
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);

        // A freshly registered member must not be able to record payments.
        var email = $"member-{Guid.NewGuid():N}@example.com";
        var register = await anonymous.PostAsJsonAsync("/api/auth/register", new
        {
            email,
            password = "Passw0rd123",
            firstName = "Api",
            lastName = "Member"
        });
        Assert.Equal(HttpStatusCode.OK, register.StatusCode);
        var member = await register.Content.ReadFromJsonAsync<TokenPayload>();
        using var memberClient = factory.CreateClient();
        memberClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", member!.Token);
        var forbidden = await memberClient.PostAsJsonAsync("/api/payments/charge", new
        {
            bookingId = 1,
            amount = 10m,
            creditCardNumber = "4242424242424242"
        });
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task Flight_search_validates_input_and_returns_ids()
    {
        using var client = factory.CreateClient();
        var past = await client.PostAsJsonAsync("/api/flights/search", new
        {
            origin = "New York", destination = "Los Angeles",
            departureDate = DateTime.Today.AddDays(-1)
        });
        Assert.Equal(HttpStatusCode.BadRequest, past.StatusCode);

        var search = await client.PostAsJsonAsync("/api/flights/search", new
        {
            origin = "New York", destination = "Los Angeles",
            departureDate = new DateTime(2030, 6, 15)
        });
        Assert.Equal(HttpStatusCode.OK, search.StatusCode);
        var json = await search.Content.ReadAsStringAsync();
        Assert.Contains("flightId", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("AR101", json);
    }

    private sealed record TokenPayload(string Token, DateTime ExpiresAt, string Role);
}
