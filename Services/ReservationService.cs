using System.Security.Cryptography;
using AirlineReservation.Data;
using AirlineReservation.Models;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Services;

/// <summary>
/// Owns every mutation of bookings, seat inventory, payments and SkyMiles so the
/// MVC portal, the REST API and the admin area all follow the same rules.
/// </summary>
public class ReservationService(ApplicationDbContext db)
{
    public async Task<(bool Success, string Message, Booking? Booking)> CreateAsync(int userId, BookingRequest request, bool block, CancellationToken ct = default)
    {
        var count = request.PassengerCount;
        if (count <= 0) return (false, "At least one passenger is required.", null);
        if (request.Passengers.Count < count) return (false, "Please provide details for every passenger.", null);
        if (!block && !IsValidCard(request.CreditCardNumber)) return (false, "Enter a valid card number to purchase the ticket.", null);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var flight = await db.Flights.Include(x => x.OriginAirport).Include(x => x.DestinationAirport)
            .Include(x => x.OriginCity).Include(x => x.DestinationCity)
            .SingleOrDefaultAsync(x => x.FlightId == request.FlightId, ct);
        if (flight is null) return (false, "Flight was not found.", null);
        if (flight.FlightStatus != FlightStatus.Scheduled) return (false, $"Flight {flight.FlightNumber} is not open for booking.", null);
        if (flight.Departure <= DateTime.Now) return (false, "This flight has already departed.", null);
        if (block && flight.Departure <= DateTime.Now.AddDays(14)) return (false, "Tickets cannot be blocked within two weeks of departure.", null);
        if (flight.EconomySeats < count) return (false, "There are not enough available economy seats.", null);

        flight.EconomySeats -= count;
        var booking = new Booking
        {
            UserId = userId,
            FlightId = flight.FlightId,
            BookingType = block ? BookingType.Blocked : BookingType.Confirmed,
            BlockingNumber = block ? await NewBlockingNumberAsync(ct) : null,
            ConfirmationNumber = block ? null : await NewConfirmationNumberAsync(ct),
            NumberOfAdults = request.NumberOfAdults,
            NumberOfChildren = request.NumberOfChildren,
            NumberOfSeniors = request.NumberOfSeniors,
            TotalPrice = flight.TicketPrice * count,
            BookingDate = DateTime.UtcNow,
            DepartureDate = flight.Departure,
            EmergencyContactName = TrimToNull(request.EmergencyContactName),
            EmergencyContactPhone = TrimToNull(request.EmergencyContactPhone)
        };
        AddPassengers(booking, request);
        db.Bookings.Add(booking);

        if (!block)
        {
            db.Payments.Add(new Payment
            {
                Booking = booking,
                Amount = booking.TotalPrice,
                CreditCardNumberMasked = Mask(request.CreditCardNumber),
                TransactionType = PaymentTransactionType.Charge,
                Status = PaymentStatus.Completed
            });
            await AdjustMilesAsync(userId, booking, (int)booking.TotalPrice, "SkyMiles earned for ticket purchase", ct);
            db.Notifications.Add(new Notification { UserId = userId, Booking = booking, Type = NotificationType.ConfirmationNotice, ScheduledSendDate = DateTime.UtcNow });
        }
        else if (flight.Departure > DateTime.Now.AddDays(21))
        {
            db.Notifications.Add(new Notification { UserId = userId, Booking = booking, Type = NotificationType.BlockingReminder, ScheduledSendDate = flight.Departure.AddDays(-21) });
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return (true, block ? "Fare hold created." : "Booking created.", booking);
    }

    public async Task<(bool Success, string Message)> ConfirmAsync(int userId, string blockingNumber, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(blockingNumber)) return (false, "Enter the blocking number to confirm this hold.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var reference = blockingNumber.Trim();
        var booking = await db.Bookings.Include(x => x.Flight)
            .SingleOrDefaultAsync(x => x.UserId == userId && x.BlockingNumber == reference && x.BookingStatus == BookingStatus.Active, ct);
        if (booking is null || booking.BookingType != BookingType.Blocked) return (false, "Valid blocked booking not found.");
        if (booking.Flight.Departure <= DateTime.Now) return (false, "This flight has already departed; the blocked ticket can no longer be confirmed.");
        if (booking.Flight.Departure <= DateTime.Now.AddDays(14)) return (false, "This fare hold has expired. Please book a new ticket.");

        booking.BookingType = BookingType.Confirmed;
        booking.ConfirmationNumber = await NewConfirmationNumberAsync(ct);
        booking.UpdatedAt = DateTime.UtcNow;
        db.Payments.Add(new Payment
        {
            BookingId = booking.BookingId,
            Amount = booking.TotalPrice,
            CreditCardNumberMasked = "****",
            TransactionType = PaymentTransactionType.Charge,
            Status = PaymentStatus.Completed
        });
        await AdjustMilesAsync(userId, booking, (int)booking.TotalPrice, "SkyMiles earned for confirmed fare hold", ct);
        db.Notifications.Add(new Notification { UserId = userId, BookingId = booking.BookingId, Type = NotificationType.ConfirmationNotice, ScheduledSendDate = DateTime.UtcNow });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return (true, "Booking confirmed. Your e-ticket is ready.");
    }

    public async Task<(bool Success, string Message, decimal Refund)> CancelAsync(int userId, int bookingId, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var booking = await db.Bookings.Include(x => x.Flight)
            .SingleOrDefaultAsync(x => x.BookingId == bookingId && x.UserId == userId, ct);
        if (booking is null || booking.BookingStatus != BookingStatus.Active) return (false, "Active booking not found.", 0);

        var days = (booking.Flight.Departure - DateTime.Now).TotalDays;
        var rule = await db.CancellationRules
            .Where(x => days >= x.MinimumDaysBeforeDeparture && (x.MaximumDaysBeforeDeparture == null || days <= x.MaximumDaysBeforeDeparture))
            .OrderByDescending(x => x.MinimumDaysBeforeDeparture)
            .FirstOrDefaultAsync(ct);
        // Blocked tickets were never paid for - nothing to refund.
        var refund = booking.BookingType == BookingType.Confirmed
            ? Math.Round(booking.TotalPrice * (rule?.RefundPercentage ?? 0) / 100m, 2)
            : 0m;

        booking.BookingStatus = BookingStatus.Cancelled;
        booking.CancellationNumber = await NewCancellationNumberAsync(ct);
        booking.UpdatedAt = DateTime.UtcNow;
        booking.Flight.EconomySeats += booking.PassengerCount;
        if (booking.BookingType == BookingType.Confirmed)
            await AdjustMilesAsync(userId, booking, -(int)booking.TotalPrice, "SkyMiles deducted on cancellation", ct);
        // Record the policy refund so admin revenue/refund reports stay accurate.
        if (refund > 0m)
        {
            db.Payments.Add(new Payment
            {
                BookingId = booking.BookingId,
                Amount = refund,
                CreditCardNumberMasked = "****",
                TransactionType = PaymentTransactionType.Refund,
                Status = PaymentStatus.Completed
            });
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return (true, "Booking cancelled.", refund);
    }

    /// <summary>
    /// Moves an active booking to a different flight. The original record is kept
    /// for audit history (status Rescheduled) and a new booking carries the
    /// passengers, seats and any fare difference.
    /// </summary>
    public async Task<(bool Success, string Message, Booking? Booking)> RescheduleAsync(int userId, int bookingId, int newFlightId, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var booking = await db.Bookings.Include(x => x.Flight).Include(x => x.Passengers)
            .SingleOrDefaultAsync(x => x.BookingId == bookingId && x.UserId == userId && x.BookingStatus == BookingStatus.Active, ct);
        if (booking is null) return (false, "Active booking not found.", null);
        var newFlight = await db.Flights.Include(x => x.OriginCity).Include(x => x.DestinationCity)
            .SingleOrDefaultAsync(x => x.FlightId == newFlightId, ct);
        if (newFlight is null || newFlight.FlightId == booking.FlightId) return (false, "Please choose a different flight.", null);
        if (newFlight.FlightStatus != FlightStatus.Scheduled || newFlight.Departure <= DateTime.Now) return (false, "That flight is not available for rescheduling.", null);
        if (newFlight.OriginCityId != booking.Flight.OriginCityId || newFlight.DestinationCityId != booking.Flight.DestinationCityId)
            return (false, "The new flight must serve the same route.", null);
        if (newFlight.EconomySeats < booking.PassengerCount) return (false, "Not enough economy seats on the selected flight.", null);

        var now = DateTime.UtcNow;
        // Release the old seats and mark the original booking rescheduled.
        booking.Flight.EconomySeats += booking.PassengerCount;
        booking.BookingStatus = BookingStatus.Rescheduled;
        booking.UpdatedAt = now;

        var carried = new Booking
        {
            UserId = booking.UserId,
            FlightId = newFlight.FlightId,
            BookingType = booking.BookingType,
            ConfirmationNumber = booking.BookingType == BookingType.Confirmed ? await NewConfirmationNumberAsync(ct) : null,
            BlockingNumber = booking.BookingType == BookingType.Blocked ? await NewBlockingNumberAsync(ct) : null,
            NumberOfAdults = booking.NumberOfAdults,
            NumberOfChildren = booking.NumberOfChildren,
            NumberOfSeniors = booking.NumberOfSeniors,
            TotalPrice = newFlight.TicketPrice * booking.PassengerCount,
            DepartureDate = newFlight.Departure,
            BookingDate = now,
            EmergencyContactName = booking.EmergencyContactName,
            EmergencyContactPhone = booking.EmergencyContactPhone
        };
        foreach (var p in booking.Passengers)
            carried.Passengers.Add(new Passenger { FirstName = p.FirstName, LastName = p.LastName, PassengerType = p.PassengerType, PassportNumber = p.PassportNumber });

        newFlight.EconomySeats -= booking.PassengerCount;
        db.Bookings.Add(carried);

        // Settle the fare difference so revenue and refund reporting stays correct.
        var difference = carried.TotalPrice - booking.TotalPrice;
        if (booking.BookingType == BookingType.Confirmed && difference != 0m)
        {
            db.Payments.Add(new Payment
            {
                Booking = carried,
                Amount = Math.Abs(difference),
                CreditCardNumberMasked = "****",
                TransactionType = difference > 0m ? PaymentTransactionType.Charge : PaymentTransactionType.Refund,
                Status = PaymentStatus.Completed
            });
            await AdjustMilesAsync(userId, carried, difference > 0m ? (int)difference : -(int)Math.Abs(difference), "SkyMiles adjusted for rescheduled itinerary", ct);
        }

        db.Notifications.Add(new Notification { UserId = booking.UserId, Booking = carried, Type = NotificationType.ScheduleChange, ScheduledSendDate = now });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return (true, "Ticket rescheduled. Your new itinerary is confirmed below.", carried);
    }

    /// <summary>
    /// Administrative status override that keeps seat inventory consistent.
    /// Rescheduled bookings cannot be reactivated because their seats were moved
    /// to the replacement booking.
    /// </summary>
    public async Task<(bool Success, string Message)> SetStatusAsync(int bookingId, BookingStatus newStatus, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var booking = await db.Bookings.Include(x => x.Flight).SingleOrDefaultAsync(x => x.BookingId == bookingId, ct);
        if (booking is null) return (false, "Booking not found.");
        var oldStatus = booking.BookingStatus;
        if (oldStatus == newStatus) return (true, "Booking status is already up to date.");

        if (oldStatus == BookingStatus.Rescheduled && newStatus == BookingStatus.Active)
            return (false, "A rescheduled booking cannot be reactivated. Reschedule the replacement booking instead.");

        if (newStatus == BookingStatus.Active)
        {
            if (booking.Flight.EconomySeats < booking.PassengerCount) return (false, "Not enough seats available on the flight to reactivate this booking.");
            booking.Flight.EconomySeats -= booking.PassengerCount;
        }
        else if (oldStatus == BookingStatus.Active)
        {
            booking.Flight.EconomySeats += booking.PassengerCount;
            if (booking.BookingType == BookingType.Confirmed && newStatus == BookingStatus.Cancelled)
                await AdjustMilesAsync(booking.UserId, booking, -(int)booking.TotalPrice, "SkyMiles deducted on admin cancellation", ct);
        }

        if (newStatus == BookingStatus.Cancelled)
            booking.CancellationNumber ??= await NewCancellationNumberAsync(ct);

        booking.BookingStatus = newStatus;
        booking.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return (true, $"Booking status updated to {newStatus}.");
    }

    private static void AddPassengers(Booking booking, BookingRequest request)
    {
        var adults = request.NumberOfAdults;
        var children = request.NumberOfChildren;
        for (var i = 0; i < request.PassengerCount; i++)
        {
            var p = request.Passengers[i];
            var expectedType = i < adults ? "Adult" : i < adults + children ? "Child" : "Senior";
            booking.Passengers.Add(new Passenger
            {
                FirstName = p.FirstName.Trim(),
                LastName = p.LastName.Trim(),
                // Always derive the category from the party mix so a tampered
                // form cannot reclassify a child as an adult (fare rules).
                PassengerType = expectedType,
                PassportNumber = TrimToNull(p.PassportNumber)
            });
        }
    }

    // Adjust the SkyMiles balance and keep an auditable transaction entry for the member's history.
    private async Task AdjustMilesAsync(int userId, Booking booking, int milesChange, string reason, CancellationToken ct)
    {
        if (milesChange == 0) return;
        var user = await db.Users.FindAsync([userId], ct);
        if (user is null) return;
        user.SkyMiles = Math.Max(0, user.SkyMiles + milesChange);
        user.UpdatedAt = DateTime.UtcNow;
        db.SkyMilesTransactions.Add(new SkyMilesTransaction { UserId = userId, Booking = booking, MilesChange = milesChange, Reason = reason });
    }

    // Human-friendly reference numbers, e.g. AW-847291 / BLK-492017 / CAN-883104, with collision-safe retries.
    private async Task<string> NumberAsync(string prefix, CancellationToken ct)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var candidate = $"{prefix}-{RandomNumberGenerator.GetInt32(100000, 1000000)}";
            var taken = await db.Bookings.AnyAsync(x => x.ConfirmationNumber == candidate || x.BlockingNumber == candidate || x.CancellationNumber == candidate, ct);
            if (!taken) return candidate;
        }
        return $"{prefix}-{DateTime.UtcNow:HHmmssfff}";
    }

    public Task<string> NewConfirmationNumberAsync(CancellationToken ct = default) => NumberAsync("AW", ct);
    public Task<string> NewBlockingNumberAsync(CancellationToken ct = default) => NumberAsync("BLK", ct);
    public Task<string> NewCancellationNumberAsync(CancellationToken ct = default) => NumberAsync("CAN", ct);

    private static bool IsValidCard(string? card)
    {
        var digits = new string((card ?? string.Empty).Where(char.IsDigit).ToArray());
        return digits.Length is >= 12 and <= 19;
    }

    private static string Mask(string? card)
    {
        var digits = new string((card ?? string.Empty).Where(char.IsDigit).ToArray());
        return digits.Length < 4 ? "****" : $"****{digits[^4..]}";
    }

    private static string? TrimToNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
