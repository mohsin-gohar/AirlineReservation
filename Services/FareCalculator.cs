using AirlineReservation.Data;
using AirlineReservation.Models;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Services;

/// <summary>
/// Single source of truth for seat inventory and fare rules. Search, booking,
/// cancellation and reschedule all call these helpers so the price a guest sees
/// is the price the booking engine charges.
/// </summary>
public static class FareCalculator
{
    public const int EconomySeatClassId = 1;
    public const int BusinessSeatClassId = 2;

    /// <summary>Flexible pricing policy: discount applied when the ticket is bought early enough.</summary>
    public const int MinAdvancePurchaseDays = 21;
    public const decimal AdvancePurchaseDiscountPercent = 10m;

    public static int SeatsFor(Flight flight, int seatClassId) =>
        seatClassId == BusinessSeatClassId ? flight.BusinessSeats : flight.EconomySeats;

    public static bool SeatsAvailable(Flight flight, int seatClassId, int travelers) =>
        travelers <= 0 || SeatsFor(flight, seatClassId) >= travelers;

    /// <summary>Applies a signed seat adjustment (negative to reserve, positive to release).</summary>
    public static void AdjustSeats(Flight flight, int seatClassId, int delta)
    {
        // Never allow negative inventory; callers still verify SeatsAvailable before reserving.
        if (seatClassId == BusinessSeatClassId) flight.BusinessSeats = Math.Max(0, flight.BusinessSeats + delta);
        else flight.EconomySeats = Math.Max(0, flight.EconomySeats + delta);
    }

    public static decimal ApplyPricingPolicy(decimal price, DateTime departure)
    {
        var effective = price;
        if ((departure - DateTime.UtcNow).TotalDays >= MinAdvancePurchaseDays)
            effective *= 1m - AdvancePurchaseDiscountPercent / 100m;
        return decimal.Round(effective, 2);
    }

    /// <summary>Returns the effective per-traveler fare for a flight/class combination.</summary>
    public static async Task<decimal> GetFareAsync(ApplicationDbContext db, Flight flight, int seatClassId, CancellationToken ct = default)
    {
        var fare = await db.FlightFares.AsNoTracking()
            .Where(x => x.FlightSchedule.FlightId == flight.FlightId && x.SeatClassId == seatClassId)
            .OrderByDescending(x => x.FlightScheduleId)
            .FirstOrDefaultAsync(ct);
        var price = fare?.CurrentPrice > 0 ? fare.CurrentPrice : flight.TicketPrice;
        return ApplyPricingPolicy(price, flight.Departure);
    }
}
