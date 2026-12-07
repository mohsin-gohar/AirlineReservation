using AirlineReservation.Data;
using AirlineReservation.DTOs;
using AirlineReservation.Services;
using AirlineReservation.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace AirlineReservation.Areas.Admin.Controllers;

[ApiController, Area("Admin"), Authorize(Policy="AdminClerk"), Route("api/admin/flights")]
public class AdminFlightController(ApplicationDbContext db) : ControllerBase
{
    /// <summary>Lists flights with schedules and fares.</summary>
    [HttpGet] public async Task<IActionResult> List()=>Ok(await db.Flights.AsNoTracking()
        .Select(x=>new FlightResponse(x.FlightId,x.FlightNumber,x.OriginCityId,x.DestinationCityId,x.OriginAirportId,x.DestinationAirportId,x.DepartureDate,x.DepartureTime,x.ArrivalTime,x.Duration,x.EconomySeats,x.BusinessSeats,x.TicketPrice,x.FlightStatus)).ToListAsync());
    /// <summary>Creates a flight from a validated DTO (no mass assignment of navigation props / RowVersion).</summary>
    [HttpPost] public async Task<IActionResult> Create(FlightAdminRequest r){ if(!ModelState.IsValid)return ValidationProblem(ModelState); var f=Map(r); db.Flights.Add(f); await db.SaveChangesAsync(); return CreatedAtAction(nameof(List),new{id=f.FlightId},Project(f)); }
    /// <summary>Updates a flight from a validated DTO.</summary>
    [HttpPut("{id:int}")] public async Task<IActionResult> Update(int id,FlightAdminRequest r){ if(!ModelState.IsValid)return ValidationProblem(ModelState); var f=await db.Flights.FindAsync(id); if(f==null)return NotFound(); Apply(f,r); await db.SaveChangesAsync(); return Ok(Project(f)); }
    /// <summary>Deletes a flight.</summary>
    [HttpDelete("{id:int}")] public async Task<IActionResult> Delete(int id){ var f=await db.Flights.FindAsync(id); if(f==null)return NotFound(); db.Remove(f); await db.SaveChangesAsync(); return NoContent(); }
    /// <summary>Manually adjusts available seats; rejects negative inventory or availability beyond implied capacity.</summary>
    [HttpPut("{id:int}/seats")] public async Task<IActionResult> Seats(int id,SeatAdjustmentRequest r){
        if(r.EconomySeats<0||r.BusinessSeats<0)return BadRequest("Seat counts cannot be negative.");
        var f=await db.Flights.FindAsync(id); if(f==null)return NotFound();
        // Capacity is implied by current availability plus seats held by ACTIVE bookings
        // (confirmed and blocked holds, in the cabin actually booked). Availability may be
        // released but never inflated past that capacity.
        var booked = await db.Bookings.Where(b=>b.FlightId==id && b.BookingStatus==BookingStatus.Active)
            .GroupBy(b=>b.SeatClassId)
            .Select(g=>new { SeatClassId=g.Key, Seats=g.Sum(b=>b.NumberOfAdults+b.NumberOfChildren+b.NumberOfSeniors) })
            .ToListAsync();
        var bookedEco = booked.Where(x=>x.SeatClassId!=FareCalculator.BusinessSeatClassId).Sum(x=>x.Seats);
        var bookedBiz = booked.Where(x=>x.SeatClassId==FareCalculator.BusinessSeatClassId).Sum(x=>x.Seats);
        if(r.EconomySeats > f.EconomySeats + bookedEco) return BadRequest($"Economy availability cannot exceed capacity ({f.EconomySeats + bookedEco}).");
        if(r.BusinessSeats > f.BusinessSeats + bookedBiz) return BadRequest($"Business availability cannot exceed capacity ({f.BusinessSeats + bookedBiz}).");
        f.EconomySeats=r.EconomySeats; f.BusinessSeats=r.BusinessSeats;
        try { await db.SaveChangesAsync(); }
        catch (Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException) { return Conflict("The flight inventory changed concurrently. Reload and retry."); }
        return Ok(Project(f));
    }

    private static FlightResponse Project(Flight f)=>new(f.FlightId,f.FlightNumber,f.OriginCityId,f.DestinationCityId,f.OriginAirportId,f.DestinationAirportId,f.DepartureDate,f.DepartureTime,f.ArrivalTime,f.Duration,f.EconomySeats,f.BusinessSeats,f.TicketPrice,f.FlightStatus);

    private static Flight Map(FlightAdminRequest r){ var f=new Flight(); Apply(f,r); return f; }
    private static void Apply(Flight f, FlightAdminRequest r)
    {
        f.FlightNumber=r.FlightNumber; f.OriginCityId=r.OriginCityId; f.DestinationCityId=r.DestinationCityId;
        f.OriginAirportId=r.OriginAirportId; f.DestinationAirportId=r.DestinationAirportId;
        f.DepartureDate=r.DepartureDate; f.DepartureTime=r.DepartureTime; f.ArrivalTime=r.ArrivalTime; f.Duration=r.Duration;
        f.EconomySeats=Math.Max(0,r.EconomySeats); f.BusinessSeats=Math.Max(0,r.BusinessSeats); f.TicketPrice=r.TicketPrice; f.FlightStatus=r.FlightStatus;
    }
}
[ApiController, Area("Admin"), Authorize(Policy="AdminClerk"), Route("api/admin/bookings")]
public class AdminBookingController(ApplicationDbContext db, ReservationService reservations) : ControllerBase
{
    /// <summary>Lists bookings with optional status filtering.</summary>
    [HttpGet] public async Task<IActionResult> List(BookingStatus? status)=>Ok(await db.Bookings.AsNoTracking().Where(x=>status==null||x.BookingStatus==status)
        .Select(x=>new BookingResponse(x.BookingId,x.UserId,x.FlightId,x.BookingType,x.BookingStatus,x.NumberOfAdults,x.NumberOfChildren,x.NumberOfSeniors,x.SeatClassId,x.TotalPrice,x.DepartureDate,x.ConfirmationNumber,x.BlockingNumber,x.CancellationNumber,x.BookingDate,x.UpdatedAt)).ToListAsync());
    /// <summary>Returns full booking details.</summary>
    [HttpGet("{id:int}")] public async Task<IActionResult> Get(int id)=>Ok(await db.Bookings.AsNoTracking().Where(x=>x.BookingId==id)
        .Select(x=>new { Booking = new BookingResponse(x.BookingId,x.UserId,x.FlightId,x.BookingType,x.BookingStatus,x.NumberOfAdults,x.NumberOfChildren,x.NumberOfSeniors,x.SeatClassId,x.TotalPrice,x.DepartureDate,x.ConfirmationNumber,x.BlockingNumber,x.CancellationNumber,x.BookingDate,x.UpdatedAt),
            Passengers = x.Passengers.Select(p=>new { p.PassengerId, p.FirstName, p.LastName, p.PassengerType }),
            Payments = x.Payments.Select(p=>new PaymentResponse(p.PaymentId,p.BookingId,p.Amount,p.CreditCardNumberMasked,p.TransactionType,p.Status,p.IdempotencyKey,p.TransactionDate)) }).SingleOrDefaultAsync());
    /// <summary>Overrides the status of a booking via the authoritative, itinerary-aware service.</summary>
    [HttpPut("{id:int}/override-status")]
    public async Task<IActionResult> Override(int id, OverrideStatusRequest request)
    {
        var b = await db.Bookings.FindAsync(id);
        if (b is null) return NotFound();
        // Rescheduled is produced by the reschedule workflow (which creates the replacement leg),
        // never by a status override; only Active <-> Cancelled is a valid administrative transition.
        if (request.Status is not (BookingStatus.Active or BookingStatus.Cancelled))
            return BadRequest("Only Active and Cancelled can be overridden; Rescheduled is managed by the reschedule workflow.");
        var actor = $"api-admin#{User.Identity?.Name ?? "unknown"}";
        var result = await reservations.OverrideStatusAsync(id, request.Status, actor);
        if (!result.Success) return BadRequest(result.Message);
        return Ok(await db.Bookings.AsNoTracking().Where(x=>x.BookingId==id)
            .Select(x=>new BookingResponse(x.BookingId,x.UserId,x.FlightId,x.BookingType,x.BookingStatus,x.NumberOfAdults,x.NumberOfChildren,x.NumberOfSeniors,x.SeatClassId,x.TotalPrice,x.DepartureDate,x.ConfirmationNumber,x.BlockingNumber,x.CancellationNumber,x.BookingDate,x.UpdatedAt)).SingleAsync());
    }
}

/// <summary>Admin-only visibility and manual resolution of unreconciled external payment operations.</summary>
[ApiController, Area("Admin"), Authorize(Policy="Admin"), Route("api/admin/payment-operations")]
public class AdminPaymentOperationController(PaymentReconciliationService reconciliation) : ControllerBase
{
    /// <summary>Lists payment operations awaiting reconciliation (provider/ledger divergence).</summary>
    [HttpGet("pending-reconciliation")]
    public async Task<IActionResult> Pending()
    {
        var ops = await reconciliation.ListPendingReconciliationAsync();
        return Ok(ops.Select(x=>new PaymentOperationResponse(x.PaymentOperationId,x.OperationKey,x.CorrelationId,x.BookingId,x.TransactionType,x.Amount,x.Status,x.ProviderTransactionId,x.FailureReason,x.CreatedAt,x.UpdatedAt,x.ReconciledAt,x.ReconciliationNote)).ToList());
    }
    /// <summary>Attempts an idempotent reconciliation of a single operation. Never re-issues a charge.</summary>
    [HttpPost("{operationKey}/reconcile")]
    public async Task<IActionResult> Reconcile(string operationKey)
    {
        var resolved = await reconciliation.ReconcileAsync(operationKey);
        if (!resolved) return Ok(new { operationKey, resolved = false, message = "Operation could not be resolved automatically; manual review required." });
        return Ok(new { operationKey, resolved = true });
    }
}

[ApiController, Area("Admin"), Authorize(Policy="Admin"), Route("api/admin/users")]
public class AdminUserController(ApplicationDbContext db) : ControllerBase
{
    // Admin-only user management; never return complete User entities (no Password/PasswordHash/raw payment).
    [HttpGet] public async Task<IActionResult> List(string? search)=>Ok(await db.Users.Where(x=>search==null||x.Email.Contains(search)||x.LastName.Contains(search))
        .Select(x=>new { x.UserId, x.Email, x.FirstName, x.LastName, x.Role, x.SkyMiles, x.CreatedAt, x.UpdatedAt }).ToListAsync());
    /// <summary>Returns a user profile summary, bookings, and SkyMiles history.</summary>
    [HttpGet("{id:int}")] public async Task<IActionResult> Get(int id)=>Ok(await db.Users.Where(x=>x.UserId==id)
        .Select(x=>new { x.UserId, x.Email, x.FirstName, x.LastName, x.Role, x.SkyMiles,
            Bookings = x.Bookings.Select(b=>new { b.BookingId, b.BookingType, b.BookingStatus, b.TotalPrice, b.SeatClassId, b.ConfirmationNumber }),
            SkyMilesTransactions = x.SkyMilesTransactions.OrderByDescending(t=>t.Date).Select(t=>new { t.SkyMilesTransactionId, t.MilesChange, t.Reason, t.Date }) }).SingleOrDefaultAsync());
}

[ApiController, Area("Admin"), Authorize(Policy="AdminClerk"), Route("api/admin/reports")]
public class AdminReportsController(ApplicationDbContext db) : ControllerBase
{
    /// <summary>Returns occupancy by flight.</summary>
    [HttpGet("occupancy")] public async Task<IActionResult> Occupancy()=>Ok(await db.Flights.Select(x=>new{x.FlightId,x.FlightNumber,x.EconomySeats,x.BusinessSeats,Booked=db.Bookings.Where(b=>b.FlightId==x.FlightId&&b.BookingStatus==BookingStatus.Active).Sum(b=>b.NumberOfAdults+b.NumberOfChildren+b.NumberOfSeniors)}).ToListAsync());
    /// <summary>Returns revenue from the completed payment ledger (never summed per-leg booking totals).</summary>
    [HttpGet("revenue")]
    public async Task<IActionResult> Revenue()
    {
        var grossCharges = await db.Payments
            .Where(x => x.TransactionType == PaymentTransactionType.Charge && x.Status == PaymentStatus.Completed)
            .SumAsync(x => (decimal?)x.Amount) ?? 0m;
        var refunds = await db.Payments
            .Where(x => x.TransactionType == PaymentTransactionType.Refund && x.Status == PaymentStatus.Completed)
            .SumAsync(x => (decimal?)x.Amount) ?? 0m;
        return Ok(new { grossCharges, refunds, netRevenue = grossCharges - refunds });
    }
    /// <summary>Returns flights with available seats.</summary>
    [HttpGet("vacant-seats")] public async Task<IActionResult> VacantSeats()=>Ok(await db.Flights.AsNoTracking().Where(x=>x.EconomySeats>0||x.BusinessSeats>0)
        .Select(x=>new FlightResponse(x.FlightId,x.FlightNumber,x.OriginCityId,x.DestinationCityId,x.OriginAirportId,x.DestinationAirportId,x.DepartureDate,x.DepartureTime,x.ArrivalTime,x.Duration,x.EconomySeats,x.BusinessSeats,x.TicketPrice,x.FlightStatus)).ToListAsync());
    /// <summary>Returns users ranked by SkyMiles.</summary>
    [HttpGet("frequent-travelers")] public async Task<IActionResult> Frequent()=>Ok(await db.Users.OrderByDescending(x=>x.SkyMiles).Take(20).Select(x=>new { x.UserId, x.Email, x.FirstName, x.LastName, x.SkyMiles }).ToListAsync());
    /// <summary>Returns cancellation totals.</summary>
    [HttpGet("cancellations")]
    public async Task<IActionResult> Cancellations()
    {
        var cancelled = await db.Bookings.Where(x => x.BookingStatus == BookingStatus.Cancelled)
            .Select(x => new { x.BookingId, x.BookingDate }).ToListAsync();
        var refunds = await db.Payments.Where(x => x.TransactionType == PaymentTransactionType.Refund && x.Status == PaymentStatus.Completed)
            .GroupBy(x => x.BookingId).Select(g => new { BookingId = g.Key, Amount = g.Sum(x => x.Amount) })
            .ToDictionaryAsync(x => x.BookingId, x => x.Amount);
        return Ok(cancelled.GroupBy(x => x.BookingDate.Date)
            .Select(g => new { Date = g.Key, Count = g.Count(), Refund = g.Sum(x => refunds.GetValueOrDefault(x.BookingId)) })
            .ToList());
    }
}

[ApiController, Area("Admin"), Authorize(Policy="Admin"), Route("api/admin/cancellation-policies")]
public class AdminCancellationPolicyController(ApplicationDbContext db) : ControllerBase
{
    /// <summary>Lists cancellation policies.</summary>
    [HttpGet] public async Task<IActionResult> List()=>Ok(await db.CancellationRules.ToListAsync());
    /// <summary>Creates a cancellation policy from a validated DTO (same rules as the MVC form).</summary>
    [HttpPost] public async Task<IActionResult> Create(CancellationRuleRequest r){
        if(!ModelState.IsValid)return ValidationProblem(ModelState);
        if(r.MaximumDaysBeforeDeparture.HasValue && r.MaximumDaysBeforeDeparture < r.MinimumDaysBeforeDeparture)return BadRequest("Maximum days cannot be less than minimum days.");
        if(await HasOverlapAsync(r.MinimumDaysBeforeDeparture,r.MaximumDaysBeforeDeparture,null))return Conflict("This day range overlaps an existing cancellation rule.");
        var rule=new CancellationRule{MinimumDaysBeforeDeparture=r.MinimumDaysBeforeDeparture,MaximumDaysBeforeDeparture=r.MaximumDaysBeforeDeparture,RefundPercentage=r.RefundPercentage};
        db.CancellationRules.Add(rule);await db.SaveChangesAsync();return Ok(rule);}
    /// <summary>Updates a cancellation policy from a validated DTO.</summary>
    [HttpPut("{id:int}")] public async Task<IActionResult> Update(int id,CancellationRuleRequest r){
        if(!ModelState.IsValid)return ValidationProblem(ModelState);
        if(r.MaximumDaysBeforeDeparture.HasValue && r.MaximumDaysBeforeDeparture < r.MinimumDaysBeforeDeparture)return BadRequest("Maximum days cannot be less than minimum days.");
        var rule=await db.CancellationRules.FindAsync(id);if(rule==null)return NotFound();
        if(await HasOverlapAsync(r.MinimumDaysBeforeDeparture,r.MaximumDaysBeforeDeparture,id))return Conflict("This day range overlaps an existing cancellation rule.");
        rule.MinimumDaysBeforeDeparture=r.MinimumDaysBeforeDeparture;rule.MaximumDaysBeforeDeparture=r.MaximumDaysBeforeDeparture;rule.RefundPercentage=r.RefundPercentage;
        await db.SaveChangesAsync();return Ok(rule);}
    private async Task<bool> HasOverlapAsync(int min,int? max,int? excludeId){ var others=await db.CancellationRules.Where(x=>excludeId==null||x.CancellationRuleId!=excludeId).Select(x=>new{x.MinimumDaysBeforeDeparture,x.MaximumDaysBeforeDeparture}).ToListAsync(); return others.Any(o=>(max==null||o.MinimumDaysBeforeDeparture<=max)&&(o.MaximumDaysBeforeDeparture==null||min<=o.MaximumDaysBeforeDeparture)); }
    /// <summary>Deletes a cancellation policy.</summary>
    [HttpDelete("{id:int}")] public async Task<IActionResult> Delete(int id){var r=await db.CancellationRules.FindAsync(id);if(r==null)return NotFound();db.Remove(r);await db.SaveChangesAsync();return NoContent();}
}
