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
        var request = new BookingRequest { FlightId = r.FlightId, NumberOfAdults = r.Adults, NumberOfChildren = r.Children, NumberOfSeniors = r.Seniors, CreditCardNumber = r.CreditCardNumber,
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
        var count = booking.PassengerCount;
        if (flight.EconomySeats < count) return BadRequest("Insufficient seats.");
        var newTotal = flight.TicketPrice * count;
        var delta = newTotal - booking.TotalPrice;
        PaymentResult? adjustment = null;
        var adjustmentKey = $"resched:{booking.BookingId}:{flight.FlightId}";
        if (delta != 0m)
        {
            adjustment = delta > 0m
                ? await payments.ChargeAsync(new PaymentRequest(delta, adjustmentKey, "****", PaymentTransactionType.Charge))
                : await payments.RefundAsync(new PaymentRequest(-delta, adjustmentKey, "****", PaymentTransactionType.Refund));
            if (!adjustment.Success) return BadRequest(adjustment.FailureReason ?? "Payment adjustment failed.");
        }
        booking.Flight.EconomySeats += count;
        flight.EconomySeats -= count;
        booking.FlightId = flight.FlightId;
        booking.DepartureDate = flight.Departure;
        booking.ConfirmationNumber = $"CNF-{Guid.NewGuid():N}"[..20].ToUpperInvariant();
        booking.TotalPrice = newTotal;
        booking.UpdatedAt = DateTime.UtcNow;
        db.Notifications.Add(new Notification { UserId = booking.UserId, BookingId = booking.BookingId, Type = NotificationType.ScheduleChange, ScheduledSendDate = DateTime.UtcNow });
        if (adjustment is not null) db.Payments.Add(new Payment { BookingId = booking.BookingId, Amount = Math.Abs(delta), CreditCardNumberMasked = "****",
            TransactionType = delta > 0m ? PaymentTransactionType.Charge : PaymentTransactionType.Refund, Status = PaymentStatus.Completed,
            IdempotencyKey = adjustmentKey, GatewayTransactionId = adjustment.GatewayTransactionId, FailureReason = adjustment.FailureReason });
        await db.SaveChangesAsync();
        return Ok(booking);
    }
    private int Id=>int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
}

[ApiController, Authorize, Route("api/payments")]
public class PaymentController(ApplicationDbContext db, IPaymentGateway payments) : ControllerBase
{
    /// <summary>Records a gateway charge against a booking. Repeating a key returns the original result.</summary>
    [HttpPost("charge")]
    public async Task<IActionResult> Charge(int bookingId, decimal amount, string creditCardNumber, string idempotencyKey)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey)) return BadRequest("An idempotency key is required.");
        if (await db.Bookings.FindAsync(bookingId) is null) return NotFound();
        if (await db.Payments.AnyAsync(x => x.IdempotencyKey == idempotencyKey)) return Ok();
        var result = await payments.ChargeAsync(new PaymentRequest(amount, idempotencyKey, Mask(creditCardNumber), PaymentTransactionType.Charge));
        if (!result.Success) return BadRequest(result.FailureReason);
        db.Payments.Add(new Payment { BookingId = bookingId, Amount = amount, CreditCardNumberMasked = Mask(creditCardNumber), TransactionType = PaymentTransactionType.Charge, Status = PaymentStatus.Completed,
            IdempotencyKey = idempotencyKey, GatewayTransactionId = result.GatewayTransactionId, FailureReason = result.FailureReason });
        await db.SaveChangesAsync();
        return Ok();
    }
    /// <summary>Records a gateway refund. Repeating a key returns the original result.</summary>
    [HttpPost("refund")]
    public async Task<IActionResult> Refund(int bookingId, decimal amount, string idempotencyKey)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey)) return BadRequest("An idempotency key is required.");
        if (await db.Bookings.FindAsync(bookingId) is null) return NotFound();
        if (await db.Payments.AnyAsync(x => x.IdempotencyKey == idempotencyKey)) return Ok();
        var result = await payments.RefundAsync(new PaymentRequest(amount, idempotencyKey, "****", PaymentTransactionType.Refund));
        if (!result.Success) return BadRequest(result.FailureReason);
        db.Payments.Add(new Payment { BookingId = bookingId, Amount = amount, CreditCardNumberMasked = "****", TransactionType = PaymentTransactionType.Refund, Status = PaymentStatus.Completed,
            IdempotencyKey = idempotencyKey, GatewayTransactionId = result.GatewayTransactionId, FailureReason = result.FailureReason });
        await db.SaveChangesAsync();
        return Ok();
    }
    private static string Mask(string value)=>value.Length<4?"****":$"****{value[^4..]}";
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
