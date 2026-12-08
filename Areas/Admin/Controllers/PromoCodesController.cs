using AirlineReservation.Data;
using AirlineReservation.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Areas.Admin.Controllers;

[Area("Admin")]
[AdminAuthorize]
public class PromoCodesController(ApplicationDbContext db) : Controller
{
    public async Task<IActionResult> Index()
    {
        var promos = await db.PromoCodes.OrderByDescending(x => x.ValidUntil).ThenBy(x => x.Code).ToListAsync();
        return View(promos);
    }

    public IActionResult Create() => View(new PromoCode
    {
        DiscountType = PromoDiscountType.Percentage,
        Value = 10m,
        ValidFrom = DateTime.UtcNow,
        ValidUntil = DateTime.UtcNow.AddDays(30),
        IsActive = true
    });

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(PromoCode promo)
    {
        Normalize(promo);
        await ValidateAsync(promo, isNew: true);
        if (!ModelState.IsValid) return View(promo);

        db.PromoCodes.Add(promo);
        await db.SaveChangesAsync();
        TempData["Message"] = "Promo code created.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(int id)
    {
        var promo = await db.PromoCodes.FindAsync(id);
        return promo is null ? NotFound() : View(promo);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(PromoCode promo)
    {
        if (!await db.PromoCodes.AnyAsync(x => x.PromoCodeId == promo.PromoCodeId)) return NotFound();
        Normalize(promo);
        await ValidateAsync(promo, isNew: false);
        if (!ModelState.IsValid) return View(promo);

        // Redemptions/usage history is preserved; only the policy fields are updated.
        var existing = await db.PromoCodes.FirstAsync(x => x.PromoCodeId == promo.PromoCodeId);
        existing.Code = promo.Code;
        existing.Description = promo.Description;
        existing.DiscountType = promo.DiscountType;
        existing.Value = promo.Value;
        existing.MinimumSpend = promo.MinimumSpend;
        existing.ValidFrom = promo.ValidFrom;
        existing.ValidUntil = promo.ValidUntil;
        existing.IsActive = promo.IsActive;
        existing.MaxUses = promo.MaxUses;
        existing.MaxUsesPerUser = promo.MaxUsesPerUser;
        // Do not let admins edit UseCount; it is authoritative redemption history.
        await db.SaveChangesAsync();
        TempData["Message"] = "Promo code updated.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var promo = await db.PromoCodes.FindAsync(id);
        if (promo is null) return NotFound();
        db.PromoCodes.Remove(promo); // redemption ledger entries cascade per configuration
        await db.SaveChangesAsync();
        TempData["Message"] = "Promo code deleted.";
        return RedirectToAction(nameof(Index));
    }

    private static void Normalize(PromoCode promo)
    {
        promo.Code = (promo.Code ?? string.Empty).Trim().ToUpperInvariant();
        promo.Description = promo.Description?.Trim();
    }

    private async Task ValidateAsync(PromoCode promo, bool isNew)
    {
        if (string.IsNullOrWhiteSpace(promo.Code))
            ModelState.AddModelError(nameof(promo.Code), "Code is required.");
        if (promo.Value <= 0m)
            ModelState.AddModelError(nameof(promo.Value), "Value must be greater than zero.");
        if (promo.DiscountType == PromoDiscountType.Percentage && promo.Value > 100m)
            ModelState.AddModelError(nameof(promo.Value), "Percentage discounts cannot exceed 100.");
        if (promo.ValidUntil < promo.ValidFrom)
            ModelState.AddModelError(nameof(promo.ValidUntil), "Valid until must not precede valid from.");
        if (promo.MaxUses.HasValue && promo.MaxUses.Value < 1)
            ModelState.AddModelError(nameof(promo.MaxUses), "Maximum uses must be at least 1.");
        if (promo.MaxUsesPerUser.HasValue && promo.MaxUsesPerUser.Value < 1)
            ModelState.AddModelError(nameof(promo.MaxUsesPerUser), "Per-user limit must be at least 1.");
        if (promo.MinimumSpend.HasValue && promo.MinimumSpend.Value < 0)
            ModelState.AddModelError(nameof(promo.MinimumSpend), "Minimum spend cannot be negative.");

        // One canonical code, case-insensitively unique.
        if (!string.IsNullOrWhiteSpace(promo.Code))
        {
            var code = promo.Code;
            var clash = await db.PromoCodes.AnyAsync(x => x.Code == code
                && (!isNew ? x.PromoCodeId != promo.PromoCodeId : true));
            if (clash) ModelState.AddModelError(nameof(promo.Code), "A promo code with that name already exists.");
        }
    }
}
