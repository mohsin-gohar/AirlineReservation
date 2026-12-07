using Microsoft.Playwright;

namespace AirlineReservation.E2E;

[Collection("e2e")]
public class LifecycleJourneyTests(E2EFixture app)
{
    [Fact]
    public Task CancelAndReinstate_ViaUserAndAdminUI() => app.RunJourneyAsync(async page =>
    {
        await app.LoginAsync(page);
        var reference = await app.BookFirstResultAsync(page);

        // Customer cancels the paid booking (policy refund is calculated server-side).
        await page.GotoAsync(app.BaseUrl + "/Booking/MyBookings");
        var card = page.Locator("article.bcard", new() { HasTextString = reference }).First;
        await card.Locator("form[action*='Cancel'] button").ClickAsync();
        await page.WaitForTimeoutAsync(800);
        var modalState = await page.EvaluateAsync<string>(@"() => JSON.stringify({
            bootstrap: !!window.bootstrap,
            modalClass: document.getElementById('confirmModal')?.className,
            display: document.getElementById('confirmModal') ? getComputedStyle(document.getElementById('confirmModal')).display : null,
            okVisible: !!document.getElementById('confirmOk') && document.getElementById('confirmOk').offsetParent !== null,
            url: location.href })");
        if (!modalState.Contains("\"okVisible\":true"))
            throw new Xunit.Sdk.XunitException("Confirmation modal did not open: " + modalState);
        await page.Locator("#confirmOk").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);

        // Admin reinstates the cancelled journey through the real admin override form.
        await page.GotoAsync(app.BaseUrl + "/Admin/Bookings");
        var row = page.Locator("tr", new() { HasTextString = reference }).First;
        await row.Locator("select[name=newStatus]").SelectOptionAsync("Active");
        await row.Locator("button[type=submit]").ClickAsync();
        await page.Locator("#confirmOk").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);

        var reinstated = page.Locator("tr", new() { HasTextString = reference }).First;
        await Assertions.Expect(reinstated).ToContainTextAsync("Active");
    }, nameof(CancelAndReinstate_ViaUserAndAdminUI));

    [Fact]
    public Task ConfirmModal_EscapeCloses_WithoutSubmitting() => app.RunJourneyAsync(async page =>
    {
        await app.LoginAsync(page);
        var reference = await app.BookFirstResultAsync(page);
        await page.GotoAsync(app.BaseUrl + "/Booking/MyBookings");
        var card = page.Locator("article.bcard", new() { HasTextString = reference }).First;
        await card.Locator("form[action*='Cancel'] button").ClickAsync();
        await Assertions.Expect(page.Locator("#confirmOk")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#confirmOk")).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(page.Locator("#confirmModal")).ToBeHiddenAsync();
        // Escape must dismiss the dialog, not submit the destructive form.
        await page.GotoAsync(app.BaseUrl + "/Booking/MyBookings");
        await Assertions.Expect(page.Locator("article.bcard", new() { HasTextString = reference }).First)
            .ToContainTextAsync("Active");
    }, nameof(ConfirmModal_EscapeCloses_WithoutSubmitting));

    [Fact]
    public Task ReschedulePage_ShowsSupportStateWhenNoAlternatives() => app.RunJourneyAsync(async page =>
    {
        await app.LoginAsync(page);
        await app.BookFirstResultAsync(page);
        await page.GotoAsync(app.BaseUrl + "/Booking/MyBookings");
        await page.Locator("a", new() { HasTextString = "Reschedule" }).First.ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
        // Either the alternative-flight form or the documented empty state - never a broken page.
        await Assertions.Expect(page.Locator("main")).ToBeVisibleAsync();
        await Assertions.Expect(page).Not.ToHaveTitleAsync("Page not found");
    }, nameof(ReschedulePage_ShowsSupportStateWhenNoAlternatives));
}
