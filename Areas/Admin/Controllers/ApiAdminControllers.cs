using AirlineReservation.Data;
using AirlineReservation.DTOs;
using AirlineReservation.Models;
using AirlineReservation.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Areas.Admin.Controllers;

[ApiController, Area("Admin"), Authorize(Roles = "Admin,Clerk"), Route("api/admin/flights")]
public class AdminFlightController(ApplicationDbContext db) : ControllerBase
{
    /// <summary>Lists flights with schedules and fares.</summary>
    [HttpGet]
    public async Task<IActionResult> List() => Ok(await db.Flights.AsNoTracking().Include(x => x.Schedules).ThenInclude(x => x.Fares).ToListAsync());

    /// <summary>Creates a flight.</summary>
    [HttpPost]
    public async Task<IActionResult> Create(Flight flight)
    {
        flight.FlightNumber = (flight.FlightNumber ?? string.Empty).Trim().ToUpperInvariant();
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        if (flight.OriginCityId == flight.DestinationCityId) return BadRequest("Destination must differ from origin.");
        if (await db.Flights.AnyAsync(x => x.FlightNumber == flight.FlightNumber)) return Conflict("That flight number already exists.");
        db.Flights.Add(flight);
        await db.SaveChangesAsync();
        return CreatedAtAction(nameof(List), new { id = flight.FlightId }, flight);
    }

    /// <summary>Updates a flight.</summary>
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, Flight flight)
    {
        if (id != flight.FlightId) return BadRequest();
        var existing = await db.Flights.FindAsync(id);
        if (existing is null) return NotFound();
        flight.FlightNumber = (flight.FlightNumber ?? string.Empty).Trim().ToUpperInvariant();
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        if (flight.OriginCityId == flight.DestinationCityId) return BadRequest("Destination must differ from origin.");
        if (await db.Flights.AnyAsync(x => x.FlightNumber == flight.FlightNumber && x.FlightId != id)) return Conflict("That flight number already exists.");

        existing.FlightNumber = flight.FlightNumber;
        existing.OriginCityId = flight.OriginCityId;
        existing.DestinationCityId = flight.DestinationCityId;
        existing.OriginAirportId = flight.OriginAirportId;
        existing.DestinationAirportId = flight.DestinationAirportId;
        existing.DepartureDate = flight.DepartureDate;
        existing.DepartureTime = flight.DepartureTime;
        existing.ArrivalTime = flight.ArrivalTime;
        existing.Duration = flight.Duration;
        existing.EconomySeats = flight.EconomySeats;
        existing.BusinessSeats = flight.BusinessSeats;
        existing.TicketPrice = flight.TicketPrice;
        existing.FlightStatus = flight.FlightStatus;
        await db.SaveChangesAsync();
        return Ok(existing);
    }

    /// <summary>Deletes a flight.</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var flight = await db.Flights.FindAsync(id);
        if (flight is null) return NotFound();
        try
        {
            db.Remove(flight);
            await db.SaveChangesAsync();
            return NoContent();
        }
        catch (DbUpdateException)
        {
            return Conflict("Cannot delete this flight because bookings reference it.");
        }
    }

    /// <summary>Manually adjusts available seats.</summary>
    [HttpPut("{id:int}/seats")]
    public async Task<IActionResult> Seats(int id, SeatAdjustmentRequest request)
    {
        if (request.EconomySeats < 0 || request.BusinessSeats < 0) return BadRequest("Seat counts cannot be negative.");
        var flight = await db.Flights.FindAsync(id);
        if (flight is null) return NotFound();
        flight.EconomySeats = request.EconomySeats;
        flight.BusinessSeats = request.BusinessSeats;
        await db.SaveChangesAsync();
        return Ok(flight);
    }
}

[ApiController, Area("Admin"), Authorize(Roles = "Admin,Clerk"), Route("api/admin/bookings")]
public class AdminBookingController(ApplicationDbContext db, ReservationService reservations) : ControllerBase
{
    /// <summary>Lists bookings with optional status filtering.</summary>
    [HttpGet]
    public async Task<IActionResult> List(BookingStatus? status) => Ok(await db.Bookings.AsNoTracking()
        .Include(x => x.User)
        .Include(x => x.Flight)
        .Where(x => status == null || x.BookingStatus == status)
        .OrderByDescending(x => x.BookingDate)
        .Take(500)
        .ToListAsync());

    /// <summary>Returns full booking details.</summary>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        var booking = await db.Bookings.AsNoTracking().Include(x => x.Passengers).Include(x => x.Payments)
            .SingleOrDefaultAsync(x => x.BookingId == id);
        return booking is null ? NotFound() : Ok(booking);
    }

    /// <summary>Overrides the status of a booking while keeping seat inventory consistent.</summary>
    [HttpPut("{id:int}/override-status")]
    public async Task<IActionResult> Override(int id, OverrideStatusRequest request)
    {
        var result = await reservations.SetStatusAsync(id, request.Status);
        if (!result.Success) return BadRequest(result.Message);
        return Ok(new { bookingId = id, status = request.Status, message = result.Message });
    }
}

[ApiController, Area("Admin"), Authorize(Roles = "Admin,Clerk"), Route("api/admin/users")]
public class AdminUserController(ApplicationDbContext db) : ControllerBase
{
    /// <summary>Lists registered users.</summary>
    [HttpGet]
    public async Task<IActionResult> List(string? search)
    {
        var term = (search ?? string.Empty).Trim();
        return Ok(await db.Users.AsNoTracking()
            .Where(x => term == "" || x.Email.Contains(term) || x.LastName.Contains(term) || x.FirstName.Contains(term))
            .OrderBy(x => x.LastName)
            .Take(200)
            .ToListAsync());
    }

    /// <summary>Returns a user profile, bookings, and SkyMiles history.</summary>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        var user = await db.Users.AsNoTracking().Include(x => x.Bookings).Include(x => x.SkyMilesTransactions)
            .SingleOrDefaultAsync(x => x.UserId == id);
        return user is null ? NotFound() : Ok(user);
    }
}

[ApiController, Area("Admin"), Authorize(Roles = "Admin,Clerk"), Route("api/admin/reports")]
public class AdminReportsController(ApplicationDbContext db) : ControllerBase
{
    /// <summary>Returns occupancy by flight.</summary>
    [HttpGet("occupancy")]
    public async Task<IActionResult> Occupancy()
    {
        var rows = await db.Flights.AsNoTracking().Select(x => new
        {
            x.FlightId,
            x.FlightNumber,
            AvailableSeats = x.EconomySeats + x.BusinessSeats,
            Booked = db.Bookings.Where(b => b.FlightId == x.FlightId && b.BookingStatus == BookingStatus.Active)
                .Sum(b => b.NumberOfAdults + b.NumberOfChildren + b.NumberOfSeniors)
        }).ToListAsync();
        return Ok(rows.Select(x => new
        {
            x.FlightId,
            x.FlightNumber,
            Capacity = x.AvailableSeats + x.Booked,
            x.Booked,
            x.AvailableSeats
        }));
    }

    /// <summary>Returns confirmed booking revenue.</summary>
    [HttpGet("revenue")]
    public async Task<IActionResult> Revenue() => Ok(await db.Bookings
        .Where(x => x.BookingType == BookingType.Confirmed && x.BookingStatus == BookingStatus.Active)
        .SumAsync(x => (decimal?)x.TotalPrice) ?? 0);

    /// <summary>Returns flights with available seats.</summary>
    [HttpGet("vacant-seats")]
    public async Task<IActionResult> VacantSeats() => Ok(await db.Flights.AsNoTracking().Where(x => x.EconomySeats > 0 || x.BusinessSeats > 0).ToListAsync());

    /// <summary>Returns users ranked by SkyMiles.</summary>
    [HttpGet("frequent-travelers")]
    public async Task<IActionResult> Frequent() => Ok(await db.Users.AsNoTracking().OrderByDescending(x => x.SkyMiles).Take(20).ToListAsync());

    /// <summary>Returns cancellation totals with actual refunded amounts.</summary>
    [HttpGet("cancellations")]
    public async Task<IActionResult> Cancellations()
    {
        var rows = await db.Bookings.AsNoTracking()
            .Where(x => x.BookingStatus == BookingStatus.Cancelled)
            .Select(x => new
            {
                x.BookingDate,
                Refund = db.Payments.Where(p => p.BookingId == x.BookingId && p.TransactionType == PaymentTransactionType.Refund)
                    .Sum(p => (decimal?)p.Amount) ?? 0m
            })
            .ToListAsync();
        return Ok(rows.GroupBy(x => x.BookingDate.Date)
            .Select(g => new { Date = g.Key, Count = g.Count(), Refund = g.Sum(x => x.Refund) })
            .OrderByDescending(x => x.Date));
    }
}

[ApiController, Area("Admin"), Authorize(Roles = "Admin"), Route("api/admin/cancellation-policies")]
public class AdminCancellationPolicyController(ApplicationDbContext db) : ControllerBase
{
    /// <summary>Lists cancellation policies.</summary>
    [HttpGet]
    public async Task<IActionResult> List() => Ok(await db.CancellationRules.AsNoTracking().OrderByDescending(x => x.MinimumDaysBeforeDeparture).ToListAsync());

    /// <summary>Creates a cancellation policy.</summary>
    [HttpPost]
    public async Task<IActionResult> Create(CancellationRule rule)
    {
        var error = await ValidateRuleAsync(rule);
        if (error is not null) return BadRequest(error);
        db.CancellationRules.Add(rule);
        await db.SaveChangesAsync();
        return Ok(rule);
    }

    /// <summary>Updates a cancellation policy.</summary>
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, CancellationRule rule)
    {
        if (id != rule.CancellationRuleId) return BadRequest();
        if (!await db.CancellationRules.AnyAsync(x => x.CancellationRuleId == id)) return NotFound();
        var error = await ValidateRuleAsync(rule, id);
        if (error is not null) return BadRequest(error);
        db.CancellationRules.Update(rule);
        await db.SaveChangesAsync();
        return Ok(rule);
    }

    /// <summary>Deletes a cancellation policy.</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var rule = await db.CancellationRules.FindAsync(id);
        if (rule is null) return NotFound();
        db.Remove(rule);
        await db.SaveChangesAsync();
        return NoContent();
    }

    private async Task<string?> ValidateRuleAsync(CancellationRule rule, int? currentId = null)
    {
        if (rule.MinimumDaysBeforeDeparture < 0) return "Minimum days must be zero or greater.";
        if (rule.RefundPercentage is < 0 or > 100) return "Refund percentage must be between 0 and 100.";
        if (rule.MaximumDaysBeforeDeparture.HasValue && rule.MaximumDaysBeforeDeparture < rule.MinimumDaysBeforeDeparture)
            return "Maximum days cannot be less than minimum days.";
        var overlaps = await db.CancellationRules.AnyAsync(x =>
            (currentId == null || x.CancellationRuleId != currentId) &&
            x.MinimumDaysBeforeDeparture == rule.MinimumDaysBeforeDeparture &&
            x.MaximumDaysBeforeDeparture == rule.MaximumDaysBeforeDeparture);
        return overlaps ? "A rule with the same day range already exists." : null;
    }
}
