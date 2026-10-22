using System.Net;
using Xunit;

namespace AirlineReservation.Tests;

public class PageSmokeTests(TestAppFactory factory) : IClassFixture<TestAppFactory>
{
    [Theory]
    [InlineData("/")]
    [InlineData("/Flight/Search")]
    [InlineData("/Home/Offers")]
    [InlineData("/Home/Destinations")]
    [InlineData("/Home/About")]
    [InlineData("/Home/Contact")]
    [InlineData("/Home/Privacy")]
    [InlineData("/Flight/Status")]
    [InlineData("/Booking/Status")]
    [InlineData("/Account/Login")]
    [InlineData("/Account/Register")]
    [InlineData("/health")]
    public async Task Public_pages_render(string path)
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Flight_results_list_seeded_inventory()
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/Flight/Results?OriginCityId=1&DestinationCityId=2&DepartureDate=2030-06-15&Adults=1&Children=0&Seniors=0");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("AR101", html);
        Assert.Contains("Select flight", html);
    }

    [Fact]
    public async Task Unknown_page_returns_friendly_404()
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/this-page-does-not-exist");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("404", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Security_headers_are_present()
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/");
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
    }

    [Fact]
    public async Task Admin_area_requires_sign_in()
    {
        using var client = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var response = await client.GetAsync("/Admin/Dashboard");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Account/Login", response.Headers.Location!.ToString());
    }
}
