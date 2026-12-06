using Microsoft.Playwright;

namespace AirlineReservation.E2E;

[Collection("e2e")]
public class ResponsiveTests(E2EFixture app)
{
    [Theory]
    [InlineData(1440, 900)]
    [InlineData(1280, 800)]
    [InlineData(1024, 768)]
    [InlineData(768, 1024)]
    [InlineData(430, 932)]
    [InlineData(390, 844)]
    [InlineData(375, 812)]
    [InlineData(360, 800)]
    public Task HomePage_NoHorizontalOverflow(int width, int height) =>
        app.RunJourneyAsync(async page =>
        {
            await page.GotoAsync(app.BaseUrl + "/");
            var overflow = await page.EvaluateAsync<int>("document.documentElement.scrollWidth - window.innerWidth");
            Assert.True(overflow <= 1, $"Home page overflows horizontally by {overflow}px at {width}px.");
        }, $"Home_{width}x{height}", width, height);

    [Theory]
    [InlineData(1440, 900)]
    [InlineData(1024, 768)]
    [InlineData(768, 1024)]
    [InlineData(390, 844)]
    [InlineData(360, 800)]
    public Task LoginPage_NoHorizontalOverflow_AndFormVisible(int width, int height) =>
        app.RunJourneyAsync(async page =>
        {
            await page.GotoAsync(app.BaseUrl + "/Account/Login");
            await Assertions.Expect(page.Locator(".auth-card form")).ToBeVisibleAsync();
            var overflow = await page.EvaluateAsync<int>("document.documentElement.scrollWidth - window.innerWidth");
            Assert.True(overflow <= 1, $"Login page overflows horizontally by {overflow}px at {width}px.");
        }, $"Login_{width}x{height}", width, height);

    [Fact]
    public Task MobileNavigation_Toggle_IsUsable() => app.RunJourneyAsync(async page =>
    {
        await page.GotoAsync(app.BaseUrl + "/");
        var toggle = page.Locator("[data-nav-toggle]");
        await Assertions.Expect(toggle).ToBeVisibleAsync();
        await toggle.ClickAsync();
        await Assertions.Expect(toggle).ToHaveAttributeAsync("aria-expanded", "true");
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(toggle).ToHaveAttributeAsync("aria-expanded", "false");
    }, nameof(MobileNavigation_Toggle_IsUsable), 390, 844);
}
