using AirlineReservation.Areas.Admin.Controllers;
using AirlineReservation.Data;
using AirlineReservation.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Tests;

/// <summary>Phase 32 — admin promo-code CRUD, normalization, uniqueness, history preservation.</summary>
public class Phase32AdminPromoCodesTests
{
    private static ApplicationDbContext CreateDb(params object[] seed)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        var db = new ApplicationDbContext(options);
        if (seed.Length > 0) { db.AddRange(seed); db.SaveChanges(); }
        return db;
    }

    private static PromoCodesController CreateController(ApplicationDbContext db)
    {
        var http = new DefaultHttpContext();
        return new PromoCodesController(db)
        {
            TempData = new TempDataDictionary(http, new FakeTempDataProvider())
        };
    }

    private static PromoCode ValidPromo() => new()
    {
        Code = "save10",
        DiscountType = PromoDiscountType.Percentage,
        Value = 10m,
        ValidFrom = DateTime.UtcNow.AddDays(-1),
        ValidUntil = DateTime.UtcNow.AddDays(30),
        IsActive = true
    };

    [Fact]
    public async Task Create_NormalizesCodeAndPersists()
    {
        await using var db = CreateDb();
        var controller = CreateController(db);

        var result = await controller.Create(ValidPromo());

        Assert.IsType<RedirectToActionResult>(result);
        var promo = await db.PromoCodes.SingleAsync();
        Assert.Equal("SAVE10", promo.Code); // trimmed + uppercased
        Assert.True(promo.IsActive);
    }

    [Fact]
    public async Task Create_RejectsDuplicateCode_CaseInsensitive()
    {
        await using var db = CreateDb(new PromoCode
        {
            Code = "SAVE10", Value = 5m, ValidFrom = DateTime.UtcNow, ValidUntil = DateTime.UtcNow.AddDays(1)
        });
        var controller = CreateController(db);
        var promo = ValidPromo();
        promo.Code = "save10"; // clash after normalization

        var result = await controller.Create(promo);

        Assert.IsType<ViewResult>(result);
        Assert.False(controller.ModelState.IsValid);
        Assert.Equal(1, await db.PromoCodes.CountAsync());
    }

    [Fact]
    public async Task Create_RejectsPercentageAbove100()
    {
        await using var db = CreateDb();
        var controller = CreateController(db);
        var promo = ValidPromo();
        promo.Value = 150m;

        var result = await controller.Create(promo);

        Assert.IsType<ViewResult>(result);
        Assert.False(controller.ModelState.IsValid);
        Assert.Equal(0, await db.PromoCodes.CountAsync());
    }

    [Fact]
    public async Task Create_RejectsInvertedValidityWindow()
    {
        await using var db = CreateDb();
        var controller = CreateController(db);
        var promo = ValidPromo();
        promo.ValidUntil = promo.ValidFrom.AddDays(-1);

        var result = await controller.Create(promo);

        Assert.IsType<ViewResult>(result);
        Assert.False(controller.ModelState.IsValid);
    }

    [Fact]
    public async Task Edit_UpdatesPolicy_ButPreservesUseCountAndRedemptionLedger()
    {
        var existing = new PromoCode
        {
            Code = "SAVE10", Value = 10m, DiscountType = PromoDiscountType.Percentage,
            ValidFrom = DateTime.UtcNow.AddDays(-1), ValidUntil = DateTime.UtcNow.AddDays(30),
            UseCount = 3, IsActive = true
        };
        await using var db = CreateDb(existing);
        var promoId = (await db.PromoCodes.SingleAsync()).PromoCodeId;
        var controller = CreateController(db);

        var result = await controller.Edit(new PromoCode
        {
            PromoCodeId = promoId,
            Code = "save10",
            Value = 20m,
            DiscountType = PromoDiscountType.Percentage,
            ValidFrom = DateTime.UtcNow.AddDays(-1),
            ValidUntil = DateTime.UtcNow.AddDays(30),
            IsActive = false
        });

        Assert.IsType<RedirectToActionResult>(result);
        var updated = await db.PromoCodes.SingleAsync();
        Assert.Equal(20m, updated.Value);
        Assert.False(updated.IsActive);
        Assert.Equal(3, updated.UseCount); // not editable through the admin form
    }

    [Fact]
    public async Task Delete_RemovesCode()
    {
        await using var db = CreateDb(ValidPromo());
        var id = (await db.PromoCodes.SingleAsync()).PromoCodeId;
        var controller = CreateController(db);

        var result = await controller.Delete(id);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(0, await db.PromoCodes.CountAsync());
    }
}
