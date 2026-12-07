using AirlineReservation.Data;
using AirlineReservation.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Areas.Admin.Controllers;

[Area("Admin")]
[AdminAuthorize]
public class CancellationPolicyController(ApplicationDbContext db) : Controller
{
    public async Task<IActionResult> Index()
    {
        var rules = await db.CancellationRules
            .OrderByDescending(r => r.MinimumDaysBeforeDeparture)
            .ToListAsync();
        return View(rules);
    }

    public IActionResult Create()
    {
        return View(new CancellationRule { MinimumDaysBeforeDeparture = 0, RefundPercentage = 100 });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CancellationRule rule)
    {
        if (rule.RefundPercentage < 0 || rule.RefundPercentage > 100)
            ModelState.AddModelError("RefundPercentage", "Refund percentage must be between 0 and 100.");
        if (rule.MinimumDaysBeforeDeparture < 0)
            ModelState.AddModelError("MinimumDaysBeforeDeparture", "Minimum days must be 0 or greater.");
        if (rule.MaximumDaysBeforeDeparture.HasValue && rule.MaximumDaysBeforeDeparture < rule.MinimumDaysBeforeDeparture)
            ModelState.AddModelError("MaximumDaysBeforeDeparture", "Maximum days cannot be less than minimum days.");
        await ValidateNoOverlapAsync(rule);

        if (!ModelState.IsValid) return View(rule);

        db.CancellationRules.Add(rule);
        await db.SaveChangesAsync();
        TempData["Message"] = "Cancellation rule added successfully.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(int id)
    {
        var rule = await db.CancellationRules.FindAsync(id);
        if (rule is null) return NotFound();
        return View(rule);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(CancellationRule rule)
    {
        if (!await db.CancellationRules.AnyAsync(r => r.CancellationRuleId == rule.CancellationRuleId))
            return NotFound();

        if (rule.RefundPercentage < 0 || rule.RefundPercentage > 100)
            ModelState.AddModelError("RefundPercentage", "Refund percentage must be between 0 and 100.");
        if (rule.MinimumDaysBeforeDeparture < 0)
            ModelState.AddModelError("MinimumDaysBeforeDeparture", "Minimum days must be 0 or greater.");
        if (rule.MaximumDaysBeforeDeparture.HasValue && rule.MaximumDaysBeforeDeparture < rule.MinimumDaysBeforeDeparture)
            ModelState.AddModelError("MaximumDaysBeforeDeparture", "Maximum days cannot be less than minimum days.");
        await ValidateNoOverlapAsync(rule);

        if (!ModelState.IsValid) return View(rule);

        db.CancellationRules.Update(rule);
        await db.SaveChangesAsync();
        TempData["Message"] = "Cancellation rule updated successfully.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var rule = await db.CancellationRules.FindAsync(id);
        if (rule is null) return NotFound();

        db.CancellationRules.Remove(rule);
        await db.SaveChangesAsync();
        TempData["Message"] = "Cancellation rule deleted.";
        return RedirectToAction(nameof(Index));
    }

    // A departure day must be governed by exactly one rule: ranges may not overlap.
    // A null maximum means "and beyond", so it overlaps any later range.
    private async Task ValidateNoOverlapAsync(CancellationRule rule)
    {
        var others = await db.CancellationRules
            .Where(r => r.CancellationRuleId != rule.CancellationRuleId)
            .Select(r => new { r.MinimumDaysBeforeDeparture, r.MaximumDaysBeforeDeparture })
            .ToListAsync();
        if (others.Any(o => Overlaps(rule.MinimumDaysBeforeDeparture, rule.MaximumDaysBeforeDeparture, o.MinimumDaysBeforeDeparture, o.MaximumDaysBeforeDeparture)))
            ModelState.AddModelError("MinimumDaysBeforeDeparture", "This day range overlaps an existing cancellation rule.");
    }

    internal static bool Overlaps(int min, int? max, int otherMin, int? otherMax)
        => (max is null || otherMin <= max) && (otherMax is null || min <= otherMax);
}
