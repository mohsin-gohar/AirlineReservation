using AirlineReservation.Data;
using AirlineReservation.Models;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Services;

/// <summary>Server-authoritative result of validating a promo code against a booking subtotal.</summary>
public sealed record PromoValidation(bool IsValid, string Message, decimal Discount, PromoCode? Promo)
{
    public static PromoValidation None() => new(true, string.Empty, 0m, null);

    public static PromoValidation Invalid(string message) => new(false, message, 0m, null);
}

/// <summary>
/// Single source of truth for promo-code eligibility and discount calculation. Never trusts a
/// client-supplied discount: the amount is always recomputed from the persisted code.
/// </summary>
public class PromoCodeService(ApplicationDbContext db)
{
    public async Task<PromoValidation> ValidateAsync(string? code, int userId, decimal subtotal, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(code)) return PromoValidation.None();
        var normalized = code.Trim().ToUpperInvariant();
        var promo = await db.PromoCodes.SingleOrDefaultAsync(x => x.Code == normalized, ct);
        if (promo is null) return PromoValidation.Invalid("Promo code not found.");
        if (!promo.IsActive) return PromoValidation.Invalid("This promo code is not active.");

        var now = DateTime.UtcNow;
        if (now < promo.ValidFrom) return PromoValidation.Invalid("This promo code is not valid yet.");
        if (now > promo.ValidUntil) return PromoValidation.Invalid("This promo code has expired.");
        if (promo.Value <= 0m) return PromoValidation.Invalid("This promo code has no value.");

        if (promo.MinimumSpend.HasValue && subtotal < promo.MinimumSpend.Value)
            return PromoValidation.Invalid($"A minimum spend of {promo.MinimumSpend.Value:C} is required.");

        if (promo.MaxUses.HasValue && promo.UseCount >= promo.MaxUses.Value)
            return PromoValidation.Invalid("This promo code has been fully redeemed.");

        if (promo.MaxUsesPerUser.HasValue)
        {
            var used = await db.PromoRedemptions.CountAsync(
                x => x.PromoCodeId == promo.PromoCodeId && x.UserId == userId, ct);
            if (used >= promo.MaxUsesPerUser.Value)
                return PromoValidation.Invalid("You have already used this promo code the maximum number of times.");
        }

        var discount = promo.DiscountType == PromoDiscountType.Percentage
            ? decimal.Round(subtotal * (promo.Value / 100m), 2)
            : promo.Value;
        discount = Math.Min(discount, subtotal);
        if (discount <= 0m) return PromoValidation.Invalid("This promo code cannot be applied to this booking.");

        return new PromoValidation(true, string.Empty, discount, promo);
    }

    /// <summary>
    /// Records a redemption in the same unit of work as the booking. Atomic re-check
    /// of global and per-user limits prevents concurrency over-redemption.
    /// </summary>
    public async Task<(bool Success, string Message)> RedeemAsync(PromoCode promo, int userId, Booking? booking, decimal discount, CancellationToken ct = default)
    {
        // Re-read the persisted limits inside the booking transaction; the validation query may
        // have executed in a separate transaction and another request may have redeemed the code.
        var current = await db.PromoCodes.SingleAsync(x => x.PromoCodeId == promo.PromoCodeId, ct);
        if (current.MaxUses.HasValue && current.UseCount >= current.MaxUses.Value)
            return (false, "This promo code has reached its maximum redemption limit.");

        if (current.MaxUsesPerUser.HasValue)
        {
            var used = await db.PromoRedemptions.CountAsync(
                x => x.PromoCodeId == current.PromoCodeId && x.UserId == userId, ct);
            if (used >= current.MaxUsesPerUser.Value)
                return (false, "You have reached the maximum allowed redemptions for this promo code.");
        }

        current.UseCount++;
        db.PromoRedemptions.Add(new PromoRedemption
        {
            PromoCodeId = current.PromoCodeId,
            UserId = userId,
            Booking = booking,
            DiscountAmount = discount,
            RedeemedAt = DateTime.UtcNow
        });

        return (true, string.Empty);
    }

    /// <summary>Backward-compatible synchronous helper for existing call sites.</summary>
    public void Redeem(PromoCode promo, int userId, Booking? booking, decimal discount)
    {
        promo.UseCount++;
        db.PromoRedemptions.Add(new PromoRedemption
        {
            PromoCode = promo,
            UserId = userId,
            Booking = booking,
            DiscountAmount = discount,
            RedeemedAt = DateTime.UtcNow
        });
    }
}
