using AirlineReservation.Data;
using AirlineReservation.Models;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;

namespace AirlineReservation.Services;

public class ReservationService(ApplicationDbContext db, IPaymentGateway payments)
{
    public async Task<(bool Success, string Message, Booking? Booking)> CreateAsync(int userId, BookingRequest request, bool block, CancellationToken ct = default)
    {
        var flight = await db.Flights.SingleOrDefaultAsync(x => x.FlightId == request.FlightId, ct);
        if (flight is null) return (false, "Flight was not found.", null);
        var count = request.PassengerCount;
        if (count <= 0) return (false, "At least one passenger is required.", null);
        if (block && flight.Departure <= DateTime.Now.AddDays(14)) return (false, "Tickets cannot be blocked within two weeks of departure.", null);
        if (flight.Departure <= DateTime.Now) return (false, "This flight has already departed.", null);
        // Normalise the cabin server-side; an unknown id falls back to Economy rather than trusting the client.
        var seatClassId = request.SeatClassId == FareCalculator.BusinessSeatClassId
            ? FareCalculator.BusinessSeatClassId
            : FareCalculator.EconomySeatClassId;
        if (!FareCalculator.SeatsAvailable(flight, seatClassId, count))
            return (false, $"There are not enough available {CabinName(seatClassId)} seats.", null);
        // Require a name for every traveller on the manifest.
        if (request.Passengers.Count < count) return (false, "Please provide details for every passenger.", null);

        // Price from the same fare source the search page used, so the charged total matches the quote.
        var farePerTraveler = await FareCalculator.GetFareAsync(db, flight, seatClassId, ct);
        var total = decimal.Round(farePerTraveler * count, 2);
        PaymentResult? charge = null;
        if (!block)
        {
            // Phase 7 — charge through the gateway before touching inventory; the request key is
            // stable across session retries and the DB unique index makes the record idempotent.
            charge = await payments.ChargeAsync(new PaymentRequest(total, $"buy:{request.IdempotencyKey}", Mask(request.CreditCardNumber), PaymentTransactionType.Charge), ct);
            if (!charge.Success) return (false, charge.FailureReason ?? "Payment was declined.", null);
        }

        FareCalculator.AdjustSeats(flight, seatClassId, -count);
        var booking = new Booking { UserId = userId, FlightId = flight.FlightId, BookingType = block ? BookingType.Blocked : BookingType.Confirmed,
            BlockingNumber = block ? await NewBlockingNumberAsync(ct) : null, ConfirmationNumber = block ? null : await NewConfirmationNumberAsync(ct),
            NumberOfAdults = request.NumberOfAdults, NumberOfChildren = request.NumberOfChildren, NumberOfSeniors = request.NumberOfSeniors,
            SeatClassId = seatClassId, TotalPrice = total, BookingDate = DateTime.UtcNow, DepartureDate = flight.Departure,
            EmergencyContactName = request.EmergencyContactName, EmergencyContactPhone = request.EmergencyContactPhone };
        foreach (var p in request.Passengers.Take(count)) booking.Passengers.Add(new Passenger { FirstName = p.FirstName.Trim(), LastName = p.LastName.Trim(), PassengerType = p.PassengerType, PassportNumber = p.PassportNumber });
        db.Bookings.Add(booking);
        if (!block)
        {
            db.Payments.Add(new Payment { Booking = booking, Amount = total, CreditCardNumberMasked = Mask(request.CreditCardNumber), TransactionType = PaymentTransactionType.Charge, Status = PaymentStatus.Completed,
                IdempotencyKey = $"buy:{request.IdempotencyKey}", GatewayTransactionId = charge!.GatewayTransactionId, FailureReason = charge.FailureReason });
            await AddMilesAsync(userId, booking, ct);
            db.Notifications.Add(new Notification { UserId = userId, Booking = booking, Type = NotificationType.ConfirmationNotice, ScheduledSendDate = DateTime.UtcNow });
        }
        else if (flight.Departure > DateTime.Now.AddDays(21))
        {
            db.Notifications.Add(new Notification { UserId = userId, Booking = booking, Type = NotificationType.BlockingReminder, ScheduledSendDate = flight.Departure.ToUniversalTime().AddDays(-21) });
        }
        try
        {
            // Single save keeps booking + payment + notification + seat decrement atomic.
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // RowVersion token mismatch — inventory changed while the booking was being placed.
            return (false, "Flight inventory changed while your booking was being placed. Please run a new search and try again.", null);
        }
        return (true, "Booking created.", booking);
    }

    public async Task<(bool Success, string Message)> ConfirmAsync(int userId, string blockingNumber, CancellationToken ct = default)
    {
        var booking = await db.Bookings.Include(x => x.Flight).SingleOrDefaultAsync(x => x.UserId == userId && x.BlockingNumber == blockingNumber && x.BookingStatus == BookingStatus.Active, ct);
        if (booking is null || booking.BookingType != BookingType.Blocked) return (false, "Valid blocked booking not found.");
        if (booking.Flight.Departure <= DateTime.Now) return (false, "This flight has already departed; the blocked ticket can no longer be confirmed.");
        var chargeKey = $"confirm:{booking.BookingId}";
        var charge = await payments.ChargeAsync(new PaymentRequest(booking.TotalPrice, chargeKey, "****", PaymentTransactionType.Charge), ct);
        if (!charge.Success) return (false, charge.FailureReason ?? "Payment was declined; the fare hold is still active.");
        booking.BookingType = BookingType.Confirmed; booking.ConfirmationNumber = await NewConfirmationNumberAsync(ct); booking.UpdatedAt = DateTime.UtcNow;
        db.Payments.Add(new Payment { BookingId = booking.BookingId, Amount = booking.TotalPrice, CreditCardNumberMasked = "****", TransactionType = PaymentTransactionType.Charge, Status = PaymentStatus.Completed,
            IdempotencyKey = chargeKey, GatewayTransactionId = charge.GatewayTransactionId, FailureReason = charge.FailureReason });
        await AddMilesAsync(userId, booking, ct);
        db.Notifications.Add(new Notification { UserId = userId, BookingId = booking.BookingId, Type = NotificationType.ConfirmationNotice, ScheduledSendDate = DateTime.UtcNow });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Blocked hold was consumed elsewhere — surface a conflict instead of double-charging.
            return (false, "This booking was updated elsewhere while you were confirming it. Please refresh and retry.");
        }
        return (true, "Booking confirmed.");
    }

    public async Task<(bool Success, string Message, decimal Refund)> CancelAsync(int userId, int bookingId, CancellationToken ct = default)
    {
        var booking = await db.Bookings.Include(x => x.Flight).SingleOrDefaultAsync(x => x.BookingId == bookingId && x.UserId == userId, ct);
        if (booking is null || booking.BookingStatus != BookingStatus.Active) return (false, "Active booking not found.", 0);
        if (booking.Flight.Departure <= DateTime.Now) return (false, "This flight has already departed; the booking can no longer be cancelled.", 0m);
        var days = (booking.Flight.Departure - DateTime.Now).TotalDays;
        var rule = await db.CancellationRules.Where(x => days >= x.MinimumDaysBeforeDeparture && (x.MaximumDaysBeforeDeparture == null || days <= x.MaximumDaysBeforeDeparture)).OrderByDescending(x => x.MinimumDaysBeforeDeparture).FirstOrDefaultAsync(ct);
        // Refund can never exceed the net amount actually charged for this booking.
        var charged = await db.Payments.Where(x => x.BookingId == bookingId && x.TransactionType == PaymentTransactionType.Charge && x.Status == PaymentStatus.Completed).SumAsync(x => x.Amount, ct);
        var previouslyRefunded = await db.Payments.Where(x => x.BookingId == bookingId && x.TransactionType == PaymentTransactionType.Refund && x.Status == PaymentStatus.Completed).SumAsync(x => x.Amount, ct);
        var netCharged = Math.Max(0m, charged - previouslyRefunded);
        // Blocked tickets were never paid for — nothing to refund.
        var refund = booking.BookingType == BookingType.Confirmed
            ? Math.Min(netCharged, booking.TotalPrice * (rule?.RefundPercentage ?? 0) / 100m)
            : 0m;
        PaymentResult? refundResult = null;
        var refundKey = $"refund:{booking.BookingId}";
        if (refund > 0m)
        {
            refundResult = await payments.RefundAsync(new PaymentRequest(refund, refundKey, "****", PaymentTransactionType.Refund), ct);
            if (!refundResult.Success) return (false, refundResult.FailureReason ?? "Refund failed; the booking was not cancelled.", 0m);
        }
        booking.BookingStatus = BookingStatus.Cancelled;
        booking.CancellationNumber = await NewCancellationNumberAsync(ct);
        booking.UpdatedAt = DateTime.UtcNow;
        FareCalculator.AdjustSeats(booking.Flight, booking.SeatClassId, booking.PassengerCount);
        if (booking.BookingType == BookingType.Confirmed && refund > 0m && booking.TotalPrice > 0m)
        {
            var earnedMiles = (int)booking.TotalPrice;
            var milesToReverse = (int)Math.Round(earnedMiles * (refund / booking.TotalPrice), MidpointRounding.AwayFromZero);
            await DeductMilesAsync(userId, booking, milesToReverse, ct);
        }
        // Record the policy refund so admin revenue/refund reports stay accurate.
        if (refund > 0m) db.Payments.Add(new Payment { BookingId = booking.BookingId, Amount = refund, CreditCardNumberMasked = "****", TransactionType = PaymentTransactionType.Refund, Status = PaymentStatus.Completed,
            IdempotencyKey = refundKey, GatewayTransactionId = refundResult!.GatewayTransactionId, FailureReason = refundResult.FailureReason });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return (false, "The flight inventory changed while cancelling this booking. Please retry.", 0m);
        }
        return (true, "Booking cancelled.", refund);
    }

    // Adjust the SkyMiles balance and keep an auditable transaction entry for the member's history.
    private async Task AddMilesAsync(int userId, Booking booking, CancellationToken ct)
    {
        var u = await db.Users.FindAsync([userId], ct);
        if (u is null) return;
        var miles = (int)booking.TotalPrice;
        u.SkyMiles += miles;
        db.SkyMilesTransactions.Add(new SkyMilesTransaction { UserId = userId, Booking = booking, MilesChange = miles, Reason = "SkyMiles earned for ticket purchase" });
    }
    private async Task DeductMilesAsync(int userId, Booking booking, int miles, CancellationToken ct)
    {
        if (miles <= 0) return;
        var u = await db.Users.FindAsync([userId], ct);
        if (u is null) return;
        u.SkyMiles = Math.Max(0, u.SkyMiles - miles);
        db.SkyMilesTransactions.Add(new SkyMilesTransaction { UserId = userId, Booking = booking, MilesChange = -miles, Reason = "SkyMiles reversed on cancellation" });
    }

    // Cryptographically-secure, unguessable reference numbers (not predictable 6-digit random); collision-safe retries.
    // e.g. AW-<24 hex> / BLK-<24 hex> / CAN-<24 hex>. References are not treated as authentication (ownership still required).
    private async Task<string> NumberAsync(string prefix, CancellationToken ct)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var candidate = $"{prefix}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(12))}";
            var taken = await db.Bookings.AnyAsync(x => x.ConfirmationNumber == candidate || x.BlockingNumber == candidate || x.CancellationNumber == candidate, ct);
            if (!taken) return candidate;
        }
        return $"{prefix}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(16))}";
    }
    public Task<string> NewConfirmationNumberAsync(CancellationToken ct = default) => NumberAsync("AW", ct);
    public Task<string> NewBlockingNumberAsync(CancellationToken ct = default) => NumberAsync("BLK", ct);
    public Task<string> NewCancellationNumberAsync(CancellationToken ct = default) => NumberAsync("CAN", ct);

    private static string Mask(string? card) => string.IsNullOrWhiteSpace(card) || card.Length < 4 ? "****" : $"****{card[^4..]}";
    private static string CabinName(int seatClassId) => seatClassId == FareCalculator.BusinessSeatClassId ? "business" : "economy";
}
