using System.Security.Claims;
using AirlineReservation.Data;
using AirlineReservation.DTOs;
using AirlineReservation.Models;
using AirlineReservation.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Controllers;

[ApiController, Authorize(Roles = "RegisteredUser,Admin,Clerk"), Route("api/bookings")]
public class ApiBookingController(ApplicationDbContext db, ReservationService service) : ControllerBase
{
    /// <summary>Blocks a ticket when departure is more than fourteen days away.</summary>
    [HttpPost("block")]
    public async Task<IActionResult> Block(BookingRequestDto request)
    {
        if (!IsValidParty(request)) return BadRequest("Passenger counts must total between 1 and 9 travelers.");
        var result = await service.CreateAsync(Id, Map(request), true);
        return result.Success ? Ok(ToDto(result.Booking!)) : BadRequest(result.Message);
    }

    /// <summary>Purchases a ticket, charges payment, and awards SkyMiles.</summary>
    [HttpPost("buy")]
    public async Task<IActionResult> Buy(BookingRequestDto request)
    {
        if (!IsValidParty(request)) return BadRequest("Passenger counts must total between 1 and 9 travelers.");
        var result = await service.CreateAsync(Id, Map(request), false);
        return result.Success ? Ok(ToDto(result.Booking!)) : BadRequest(result.Message);
    }

    /// <summary>Confirms a blocked booking using its blocking number.</summary>
    [HttpPost("{id:int}/confirm")]
    public async Task<IActionResult> Confirm(int id, [FromQuery] string blockingNumber)
    {
        var booking = await db.Bookings.AsNoTracking()
            .SingleOrDefaultAsync(x => x.BookingId == id && x.UserId == Id && x.BlockingNumber == blockingNumber);
        if (booking is null) return NotFound("Booking not found.");
        var result = await service.ConfirmAsync(Id, blockingNumber);
        return result.Success ? Ok(new { bookingId = id, status = "Confirmed" }) : BadRequest(result.Message);
    }

    /// <summary>Cancels a booking, restores seats, and calculates a policy refund.</summary>
    [HttpDelete("{id:int}/cancel")]
    public async Task<IActionResult> Cancel(int id)
    {
        var result = await service.CancelAsync(Id, id);
        return result.Success ? Ok(new { refund = result.Refund }) : NotFound(result.Message);
    }

    /// <summary>Returns booking status by booking identifier.</summary>
    [HttpGet("{id:int}/status")]
    public async Task<IActionResult> Status(int id)
    {
        var booking = await db.Bookings.AsNoTracking()
            .Include(x => x.Flight).ThenInclude(f => f.OriginCity)
            .Include(x => x.Flight).ThenInclude(f => f.DestinationCity)
            .Include(x => x.Passengers)
            .SingleOrDefaultAsync(x => x.BookingId == id && x.UserId == Id);
        return booking is null ? NotFound() : Ok(ToDto(booking));
    }

    /// <summary>Reschedules an active booking after checking the replacement flight.</summary>
    [HttpPut("{id:int}/reschedule")]
    public async Task<IActionResult> Reschedule(int id, [FromQuery] int newFlightId)
    {
        var result = await service.RescheduleAsync(Id, id, newFlightId);
        return result.Success ? Ok(ToDto(result.Booking!)) : BadRequest(result.Message);
    }

    private static bool IsValidParty(BookingRequestDto request) =>
        request.Adults >= 1 && request.Children >= 0 && request.Seniors >= 0 && request.Adults + request.Children + request.Seniors <= 9;

    /// <summary>Maps the DTO and synthesizes a passenger manifest when names are not supplied.</summary>
    private static BookingRequest Map(BookingRequestDto request)
    {
        var booking = new BookingRequest
        {
            FlightId = request.FlightId,
            NumberOfAdults = request.Adults,
            NumberOfChildren = request.Children,
            NumberOfSeniors = request.Seniors,
            CreditCardNumber = request.CreditCardNumber
        };
        booking.Passengers = request.Passengers is { Count: > 0 }
            ? request.Passengers
            : Enumerable.Range(0, booking.PassengerCount).Select(i => new PassengerInput
            {
                FirstName = $"Guest {i + 1}",
                LastName = "TBA",
                PassengerType = i < request.Adults ? "Adult" : i < request.Adults + request.Children ? "Child" : "Senior"
            }).ToList();
        return booking;
    }

    private static object ToDto(Booking booking) => new
    {
        booking.BookingId,
        booking.BookingType,
        booking.BookingStatus,
        booking.ConfirmationNumber,
        booking.BlockingNumber,
        booking.CancellationNumber,
        booking.TotalPrice,
        booking.BookingDate,
        booking.DepartureDate,
        booking.CheckedInAt,
        Flight = booking.Flight is null ? null : new
        {
            booking.Flight.FlightId,
            booking.Flight.FlightNumber,
            booking.Flight.DepartureDate,
            booking.Flight.DepartureTime,
            booking.Flight.ArrivalTime,
            booking.Flight.Duration,
            booking.Flight.TicketPrice,
            Origin = booking.Flight.OriginCity?.CityName,
            Destination = booking.Flight.DestinationCity?.CityName
        },
        Passengers = booking.Passengers.Select(p => new { p.PassengerId, p.FirstName, p.LastName, p.PassengerType })
    };

    private int Id => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
}

[ApiController, Authorize(Roles = "Admin,Clerk"), Route("api/payments")]
public class PaymentController(ApplicationDbContext db) : ControllerBase
{
    /// <summary>Records a charge against a booking using a masked card number.</summary>
    [HttpPost("charge")]
    public async Task<IActionResult> Charge(int bookingId, decimal amount, string creditCardNumber)
    {
        if (amount <= 0m) return BadRequest("Charge amount must be greater than zero.");
        var digits = new string((creditCardNumber ?? string.Empty).Where(char.IsDigit).ToArray());
        if (digits.Length is < 12 or > 19) return BadRequest("Enter a valid card number.");
        if (!await db.Bookings.AnyAsync(x => x.BookingId == bookingId)) return NotFound("Booking not found.");

        db.Payments.Add(new Payment
        {
            BookingId = bookingId,
            Amount = amount,
            CreditCardNumberMasked = Mask(digits),
            TransactionType = PaymentTransactionType.Charge,
            Status = PaymentStatus.Completed
        });
        await db.SaveChangesAsync();
        return Ok();
    }

    /// <summary>Records a refund against a booking.</summary>
    [HttpPost("refund")]
    public async Task<IActionResult> Refund(int bookingId, decimal amount)
    {
        if (amount <= 0m) return BadRequest("Refund amount must be greater than zero.");
        if (!await db.Bookings.AnyAsync(x => x.BookingId == bookingId)) return NotFound("Booking not found.");

        var charged = await db.Payments.Where(x => x.BookingId == bookingId && x.TransactionType == PaymentTransactionType.Charge)
            .SumAsync(x => (decimal?)x.Amount) ?? 0m;
        var refunded = await db.Payments.Where(x => x.BookingId == bookingId && x.TransactionType == PaymentTransactionType.Refund)
            .SumAsync(x => (decimal?)x.Amount) ?? 0m;
        if (amount > charged - refunded) return BadRequest("Refund exceeds the amount collected for this booking.");

        db.Payments.Add(new Payment
        {
            BookingId = bookingId,
            Amount = amount,
            CreditCardNumberMasked = "****",
            TransactionType = PaymentTransactionType.Refund,
            Status = PaymentStatus.Completed
        });
        await db.SaveChangesAsync();
        return Ok();
    }

    private static string Mask(string digits) => digits.Length < 4 ? "****" : $"****{digits[^4..]}";
}

[ApiController, Authorize(Roles = "Admin,Clerk"), Route("api/notifications")]
public class NotificationController(ApplicationDbContext db) : ControllerBase
{
    /// <summary>Returns pending notifications for administrative processing.</summary>
    [HttpGet("pending")]
    public async Task<IActionResult> Pending() => Ok(await db.Notifications.AsNoTracking()
        .Where(x => !x.Sent && x.ScheduledSendDate <= DateTime.UtcNow)
        .OrderBy(x => x.ScheduledSendDate)
        .Take(100)
        .ToListAsync());
}
