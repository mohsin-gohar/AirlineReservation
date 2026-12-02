using System.Security.Claims;
using AirlineReservation.Data;
using AirlineReservation.DTOs;
using AirlineReservation.Models;
using AirlineReservation.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace AirlineReservation.Controllers;

[ApiController, Authorize(Policy="BookingAccess"), Route("api/bookings")]
public class ApiBookingController(ApplicationDbContext db, ReservationService service, IPaymentGateway payments) : ControllerBase
{
    /// <summary>Blocks a ticket when departure is more than fourteen days away.</summary>
    [HttpPost("block")] public async Task<IActionResult> Block(BookingRequestDto r){var result=await service.CreateAsync(Id,Map(r),true);return result.Success?Ok(result.Booking):BadRequest(result.Message);}
    /// <summary>Purchases a ticket, charges payment, and awards SkyMiles.</summary>
    [HttpPost("buy")] public async Task<IActionResult> Buy(BookingRequestDto r){var result=await service.CreateAsync(Id,Map(r),false);return result.Success?Ok(result.Booking):BadRequest(result.Message);}
    /// <summary>Maps the DTO and synthesizes a passenger manifest when names are not supplied.</summary>
    private static BookingRequest Map(BookingRequestDto r)
    {
        var request = new BookingRequest { FlightId = r.FlightId, NumberOfAdults = r.Adults, NumberOfChildren = r.Children, NumberOfSeniors = r.Seniors, CreditCardNumber = r.CreditCardNumber, SeatClassId = r.SeatClassId, TripType = r.TripType, EmergencyContactName = r.EmergencyContactName, EmergencyContactPhone = r.EmergencyContactPhone,
            IdempotencyKey = string.IsNullOrWhiteSpace(r.IdempotencyKey) ? Guid.NewGuid().ToString("N") : r.IdempotencyKey.Trim() };
        request.Passengers = r.Passengers is { Count: > 0 } ? r.Passengers
            : Enumerable.Range(0, request.PassengerCount).Select(i => new PassengerInput { FirstName = $"Guest {i + 1}", LastName = "TBA", PassengerType = i < request.NumberOfAdults ? "Adult" : i < request.NumberOfAdults + request.NumberOfChildren ? "Child" : "Senior" }).ToList();
        return request;
    }
    /// <summary>Confirms a blocked booking using its blocking number.</summary>
    [HttpPost("{id:int}/confirm")] public async Task<IActionResult> Confirm(int id,[FromQuery] string blockingNumber){var result=await service.ConfirmAsync(Id,blockingNumber);return result.Success?Ok():BadRequest(result.Message);}
    /// <summary>Cancels a booking, restores seats, and calculates a policy refund.</summary>
    [HttpDelete("{id:int}/cancel")] public async Task<IActionResult> Cancel(int id){var result=await service.CancelAsync(Id,id);return result.Success?Ok(new{result.Refund}):NotFound(result.Message);}
    /// <summary>Returns booking status by booking identifier.</summary>
    [HttpGet("{id:int}/status")] public async Task<IActionResult> Status(int id)=>Ok(await db.Bookings.Include(x=>x.Flight).Include(x=>x.Passengers).SingleOrDefaultAsync(x=>x.BookingId==id&&x.UserId==Id));
    /// <summary>Reschedules a confirmed booking after checking the replacement flight and settling the fare difference.</summary>
    [HttpPut("{id:int}/reschedule")]
    public async Task<IActionResult> Reschedule(int id, [FromQuery] int newFlightId)
    {
        var booking = await db.Bookings.Include(x => x.Flight).SingleOrDefaultAsync(x => x.BookingId == id && x.UserId == Id);
        var flight = await db.Flights.FindAsync(newFlightId);
        if (booking is null || flight is null) return NotFound();
        if (booking.BookingType != BookingType.Confirmed) return BadRequest("Only confirmed bookings can be rescheduled.");
        if (booking.BookingStatus != BookingStatus.Active) return BadRequest("Only active bookings can be rescheduled.");
        if (flight.FlightStatus != FlightStatus.Scheduled || flight.Departure <= DateTime.Now) return BadRequest("That flight is not available for rescheduling.");
        if (flight.FlightId == booking.FlightId) return BadRequest("Please choose a different flight.");
        var count = booking.PassengerCount;
        // Preserve the originally booked cabin; never silently drop Business back to Economy.
        var seatClassId = booking.SeatClassId == AirlineReservation.Services.FareCalculator.BusinessSeatClassId
            ? AirlineReservation.Services.FareCalculator.BusinessSeatClassId
            : AirlineReservation.Services.FareCalculator.EconomySeatClassId;
        if (!AirlineReservation.Services.FareCalculator.SeatsAvailable(flight, seatClassId, count)) return BadRequest("Insufficient seats in your cabin.");
        // Same authoritative fare source as search/booking, applied to the booked cabin.
        var newFare = await AirlineReservation.Services.FareCalculator.GetFareAsync(db, flight, seatClassId);
        var newTotal = decimal.Round(newFare * count, 2);
        var delta = newTotal - booking.TotalPrice;
        PaymentResult? adjustment = null;
        var adjustmentKey = $"resched:{booking.BookingId}:{flight.FlightId}";
        if (delta != 0m)
        {
            adjustment = delta > 0m
                ? await payments.ChargeAsync(new PaymentRequest(delta, adjustmentKey, "****", PaymentTransactionType.Charge))
                : await payments.RefundAsync(new PaymentRequest(-delta, adjustmentKey, "****", PaymentTransactionType.Refund));
            if (!adjustment.Success) return BadRequest(adjustment.FailureReason ?? "Payment adjustment failed."); // original booking not yet modified
        }
        var oldFlight = booking.Flight;
        AirlineReservation.Services.FareCalculator.AdjustSeats(oldFlight, seatClassId, count);       // release old cabin
        AirlineReservation.Services.FareCalculator.AdjustSeats(flight, seatClassId, -count);        // reserve new cabin
        booking.FlightId = flight.FlightId;
        booking.Flight = flight;
        booking.SeatClassId = seatClassId;                                                          // preserve cabin
        booking.DepartureDate = flight.Departure;
        booking.ConfirmationNumber = $"CNF-{Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(12))}";
        booking.TotalPrice = newTotal;
        booking.UpdatedAt = DateTime.UtcNow;
        // Emergency contact intentionally preserved across reschedule.
        db.Notifications.Add(new Notification { UserId = booking.UserId, BookingId = booking.BookingId, Type = NotificationType.ScheduleChange, ScheduledSendDate = DateTime.UtcNow });
        if (adjustment is not null) db.Payments.Add(new Payment { BookingId = booking.BookingId, Amount = Math.Abs(delta), CreditCardNumberMasked = "****",
            TransactionType = delta > 0m ? PaymentTransactionType.Charge : PaymentTransactionType.Refund, Status = PaymentStatus.Completed,
            IdempotencyKey = adjustmentKey, GatewayTransactionId = adjustment.GatewayTransactionId, FailureReason = adjustment.FailureReason });
        try
        {
            await db.SaveChangesAsync(); // single save keeps release+reserve atomic
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException)
        {
            // In-memory changes are not persisted on failure; surface a conflict instead of corrupting inventory.
            return Conflict("Flight inventory changed while rescheduling. Please retry.");
        }
        return Ok(new { booking.BookingId, booking.FlightId, booking.SeatClassId, booking.TotalPrice, booking.ConfirmationNumber, booking.EmergencyContactName, booking.EmergencyContactPhone });
    }
    private int Id=>int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
}

[ApiController, Authorize(Policy="BookingAccess"), Route("api/payments")]
public class PaymentController(ApplicationDbContext db, IPaymentGateway payments) : ControllerBase
{
    // Ownership is verified server-side; an explicitly authorized Admin may act. Clerks cannot act on others' bookings.
    private bool CanAct(Booking b) => b.UserId == Id || User.IsInRole("Admin");

    /// <summary>Records a gateway charge against an owned active booking. Idempotency key is scoped to booking+operation. Positive amounts only; no raw card data.</summary>
    [HttpPost("charge")]
    public async Task<IActionResult> Charge([FromBody] AirlineReservation.DTOs.PaymentOperationRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.IdempotencyKey)) return BadRequest("An idempotency key is required.");
        if (r.Amount <= 0m) return BadRequest("Payment amount must be positive.");
        var booking = await db.Bookings.FindAsync(r.BookingId);
        if (booking is null) return NotFound();
        if (!CanAct(booking)) return Forbid();
        if (booking.BookingStatus != BookingStatus.Active) return BadRequest("Booking is not in a chargeable state.");
        var scopedKey = $"charge:{r.BookingId}:{r.IdempotencyKey}";
        if (await db.Payments.AnyAsync(x => x.IdempotencyKey == scopedKey)) return Ok(); // repeating a key returns original result
        await using var tx = await db.Database.BeginTransactionAsync();
        try
        {
            // Re-check inside the transaction to reduce duplicate concurrent charges; DB unique index is the backstop.
            if (await db.Payments.AnyAsync(x => x.IdempotencyKey == scopedKey)) { await tx.CommitAsync(); return Ok(); }
            var result = await payments.ChargeAsync(new PaymentRequest(r.Amount, scopedKey, "****", PaymentTransactionType.Charge));
            if (!result.Success) { await tx.RollbackAsync(); return BadRequest(result.FailureReason); }
            db.Payments.Add(new Payment { BookingId = r.BookingId, Amount = r.Amount, CreditCardNumberMasked = "****", TransactionType = PaymentTransactionType.Charge, Status = PaymentStatus.Completed,
                IdempotencyKey = scopedKey, GatewayTransactionId = result.GatewayTransactionId, FailureReason = result.FailureReason });
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Ok();
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException)
        {
            await tx.RollbackAsync();
            // Unique idempotency index raced us; treat as already-processed. NOTE: external payment compensation/reconciliation required (see production notes).
            return Ok();
        }
    }

    /// <summary>Records a gateway refund. Refund cannot exceed net completed charges minus prior refunds. Positive amount; scoped idempotency.</summary>
    [HttpPost("refund")]
    public async Task<IActionResult> Refund([FromBody] AirlineReservation.DTOs.PaymentOperationRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.IdempotencyKey)) return BadRequest("An idempotency key is required.");
        if (r.Amount <= 0m) return BadRequest("Refund amount must be positive.");
        var booking = await db.Bookings.FindAsync(r.BookingId);
        if (booking is null) return NotFound();
        if (!CanAct(booking)) return Forbid();
        var scopedKey = $"refund:{r.BookingId}:{r.IdempotencyKey}";
        if (await db.Payments.AnyAsync(x => x.IdempotencyKey == scopedKey)) return Ok();
        var charges = await db.Payments.Where(x => x.BookingId == r.BookingId && x.TransactionType == PaymentTransactionType.Charge && x.Status == PaymentStatus.Completed).SumAsync(x => x.Amount);
        var refunded = await db.Payments.Where(x => x.BookingId == r.BookingId && x.TransactionType == PaymentTransactionType.Refund && x.Status == PaymentStatus.Completed).SumAsync(x => x.Amount);
        var net = Math.Max(0m, charges - refunded);
        if (r.Amount > net) return BadRequest("Refund amount exceeds net completed charges."); // cannot refund more than charged; not based on client claims
        await using var tx = await db.Database.BeginTransactionAsync();
        try
        {
            if (await db.Payments.AnyAsync(x => x.IdempotencyKey == scopedKey)) { await tx.CommitAsync(); return Ok(); }
            var result = await payments.RefundAsync(new PaymentRequest(r.Amount, scopedKey, "****", PaymentTransactionType.Refund));
            if (!result.Success) { await tx.RollbackAsync(); return BadRequest(result.FailureReason); }
            db.Payments.Add(new Payment { BookingId = r.BookingId, Amount = r.Amount, CreditCardNumberMasked = "****", TransactionType = PaymentTransactionType.Refund, Status = PaymentStatus.Completed,
                IdempotencyKey = scopedKey, GatewayTransactionId = result.GatewayTransactionId, FailureReason = result.FailureReason });
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Ok();
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException)
        {
            await tx.RollbackAsync();
            return Ok();
        }
    }
    private int Id=>int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
[ApiController, Authorize(Policy="AdminClerk"), Route("api/notifications")]
public class NotificationController(ApplicationDbContext db) : ControllerBase
{
    /// <summary>Returns notifications currently due for delivery (including scheduled retries).</summary>
    [HttpGet("pending")]
    public async Task<IActionResult> Pending()
    {
        var now = DateTime.UtcNow;
        return Ok(await db.Notifications.Where(x => !x.Sent && x.ScheduledSendDate <= now && (x.NextRetryAt == null || x.NextRetryAt <= now)).ToListAsync());
    }
    /// <summary>Returns notifications whose delivery failed and are awaiting retry or manual action.</summary>
    [HttpGet("failed")] public async Task<IActionResult> Failed()=>Ok(await db.Notifications.Where(x=>!x.Sent&&x.Attempts>0).ToListAsync());
    /// <summary>Re-queues a failed notification for immediate delivery.</summary>
    [HttpPost("{id:int}/retry")]
    public async Task<IActionResult> Retry(int id)
    {
        var n = await db.Notifications.FindAsync(id);
        if (n is null) return NotFound();
        if (n.Sent) return BadRequest("Notification was already delivered.");
        n.Attempts = 0; n.NextRetryAt = DateTime.UtcNow; n.LastError = null;
        await db.SaveChangesAsync();
        return Ok(n);
    }
}
