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
public class ApiBookingController(ApplicationDbContext db, ReservationService service) : ControllerBase
{
    /// <summary>Blocks a ticket when departure is more than fourteen days away.</summary>
    [HttpPost("block")] public async Task<IActionResult> Block(BookingRequestDto r){var result=await service.CreateAsync(Id,Map(r),true);return result.Success?Ok(result.Booking):BadRequest(result.Message);}
    /// <summary>Purchases a ticket, charges payment, and awards SkyMiles.</summary>
    [HttpPost("buy")] public async Task<IActionResult> Buy(BookingRequestDto r){var result=await service.CreateAsync(Id,Map(r),false);return result.Success?Ok(result.Booking):BadRequest(result.Message);}
    /// <summary>Maps the DTO and synthesizes a passenger manifest when names are not supplied.</summary>
    private static BookingRequest Map(BookingRequestDto r)
    {
        var request = new BookingRequest { FlightId = r.FlightId, ReturnFlightId = r.ReturnFlightId, ReturnDate = r.ReturnDate, LegFlightIds = r.LegFlightIds ?? new List<int>(), NumberOfAdults = r.Adults, NumberOfChildren = r.Children, NumberOfSeniors = r.Seniors, CreditCardNumber = r.CreditCardNumber, SeatClassId = r.SeatClassId, TripType = r.TripType, EmergencyContactName = r.EmergencyContactName, EmergencyContactPhone = r.EmergencyContactPhone,
            IdempotencyKey = string.IsNullOrWhiteSpace(r.IdempotencyKey) ? Guid.NewGuid().ToString("N") : r.IdempotencyKey.Trim() };
        request.Passengers = r.Passengers is { Count: > 0 } ? r.Passengers
            : Enumerable.Range(0, request.PassengerCount).Select(i => new PassengerInput { FirstName = $"Guest {i + 1}", LastName = "TBA", PassengerType = i < request.NumberOfAdults ? "Adult" : i < request.NumberOfAdults + request.NumberOfChildren ? "Child" : "Senior" }).ToList();
        return request;
    }
    /// <summary>Confirms a blocked booking using its blocking number.</summary>
    [HttpPost("{id:int}/confirm")] public async Task<IActionResult> Confirm(int id,[FromQuery] string blockingNumber){var result=await service.ConfirmAsync(Id,blockingNumber);return result.Success?Ok():BadRequest(result.Message);}
    /// <summary>Cancels a booking, restores seats, and calculates a policy refund.</summary>
    [HttpDelete("{id:int}/cancel")] public async Task<IActionResult> Cancel(int id){var result=await service.CancelAsync(Id,id);return result.Success?Ok(new{result.Refund}):NotFound(result.Message);}
    /// <summary>Returns booking status by booking identifier (safe projection; no navigation graph).</summary>
    [HttpGet("{id:int}/status")] public async Task<IActionResult> Status(int id)=>Ok(await db.Bookings.AsNoTracking().Where(x=>x.BookingId==id&&x.UserId==Id)
        .Select(x=>new { x.BookingId, x.BookingType, x.BookingStatus, x.NumberOfAdults, x.NumberOfChildren, x.NumberOfSeniors, x.SeatClassId, x.TotalPrice, x.DepartureDate, x.ConfirmationNumber, x.BlockingNumber, x.CancellationNumber, x.BookingDate,
            Flight = new { x.Flight!.FlightId, x.Flight.FlightNumber, x.Flight.DepartureDate, x.Flight.DepartureTime, x.Flight.ArrivalTime },
            Passengers = x.Passengers.Select(p=>new { p.PassengerId, p.FirstName, p.LastName, p.PassengerType }) }).SingleOrDefaultAsync());
    /// <summary>Reschedules a confirmed booking via the authoritative service (group-aware, atomic).</summary>
    [HttpPut("{id:int}/reschedule")]
    public async Task<IActionResult> Reschedule(int id, [FromQuery] int newFlightId, [FromQuery] int? returnFlightId)
    {
        var result = await service.RescheduleAsync(Id, id, newFlightId, returnFlightId);
        if (!result.Success) return BadRequest(result.Message);
        return Ok(new { id, confirmationNumber = result.ConfirmationNumber });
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
        // Idempotency FIRST: repeating a successful key must return the original result even though the
        // outstanding balance is now zero — otherwise a legitimate retry would be rejected as "no balance".
        // A reused key with DIFFERENT payment details is a client error, never a silent replay.
        var scopedKey = $"charge:{r.BookingId}:{r.IdempotencyKey}";
        var existingCharge = await db.Payments.FirstOrDefaultAsync(x => x.IdempotencyKey == scopedKey);
        if (existingCharge is not null)
        {
            if (existingCharge.Amount != r.Amount || existingCharge.TransactionType != PaymentTransactionType.Charge)
                return Conflict("Idempotency key reused with different payment details.");
            return Ok(); // same key + same details → original result
        }
        // Compute the authoritative outstanding payable on the server — never trust the caller's amount.
        var charges = await db.Payments.Where(x => x.BookingId == r.BookingId && x.TransactionType == PaymentTransactionType.Charge && x.Status == PaymentStatus.Completed).SumAsync(x => x.Amount);
        var refunded = await db.Payments.Where(x => x.BookingId == r.BookingId && x.TransactionType == PaymentTransactionType.Refund && x.Status == PaymentStatus.Completed).SumAsync(x => x.Amount);
        var outstanding = booking.TotalPrice - (charges - refunded);
        if (booking.ItineraryId.HasValue)
        {
            // A grouped journey settles its single combined charge on the primary (earliest) leg only;
            // the other legs carry no independent payable, so they cannot be charged again.
            var primaryId = await db.Bookings.Where(x => x.ItineraryId == booking.ItineraryId)
                .OrderBy(x => x.DepartureDate).Select(x => x.BookingId).FirstAsync();
            if (primaryId != booking.BookingId) outstanding = 0m;
        }
        if (outstanding <= 0m) return BadRequest("Booking has no outstanding balance.");
        if (r.Amount > outstanding) return BadRequest($"Amount exceeds the outstanding balance of {outstanding}.");
        if (r.Amount < outstanding) return BadRequest($"Amount is less than the outstanding balance of {outstanding}.");
        await using var tx = await db.Database.BeginTransactionAsync();
        PaymentOperation? operation = null;
        try
        {
            // Durable external-payment operation record (Pending). Tracks the provider and ledger
            // phases independently so an incomplete operation can be reconciled.
            var correlationId = Guid.NewGuid().ToString("N");
            operation = new PaymentOperation
            {
                OperationKey = scopedKey, CorrelationId = correlationId, BookingId = r.BookingId,
                TransactionType = PaymentTransactionType.Charge, Amount = r.Amount,
                Status = PaymentOperationStatus.Pending
            };
            db.PaymentOperations.Add(operation);
            await db.SaveChangesAsync();
            // Re-check inside the transaction to reduce duplicate concurrent charges; DB unique index is the backstop.
            var inFlight = await db.Payments.FirstOrDefaultAsync(x => x.IdempotencyKey == scopedKey);
            if (inFlight is not null)
            {
                await tx.CommitAsync();
                if (inFlight.Amount != r.Amount || inFlight.TransactionType != PaymentTransactionType.Charge)
                    return Conflict("Idempotency key reused with different payment details.");
                return Ok();
            }
            var result = await payments.ChargeAsync(new PaymentRequest(r.Amount, scopedKey, "****", PaymentTransactionType.Charge));
            if (!result.Success)
            {
                operation.Status = PaymentOperationStatus.Failed;
                operation.FailureReason = result.FailureReason;
                operation.UpdatedAt = DateTime.UtcNow;
                await db.SaveChangesAsync();
                await tx.RollbackAsync();
                return BadRequest(result.FailureReason);
            }
            operation.Status = PaymentOperationStatus.ProviderSucceeded;
            operation.ProviderTransactionId = result.GatewayTransactionId;
            operation.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            db.Payments.Add(new Payment { BookingId = r.BookingId, Amount = r.Amount, CreditCardNumberMasked = "****", TransactionType = PaymentTransactionType.Charge, Status = PaymentStatus.Completed,
                IdempotencyKey = scopedKey, GatewayTransactionId = result.GatewayTransactionId, FailureReason = result.FailureReason });
            await db.SaveChangesAsync();
            operation.Status = PaymentOperationStatus.LedgerRecorded;
            operation.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Ok();
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException)
        {
            await tx.RollbackAsync();
            // A concurrent request with the same key won the race. The ledger row is the
            // source of truth: load it and compare the stored operation details with this request.
            var existing = await db.Payments.FirstOrDefaultAsync(x => x.IdempotencyKey == scopedKey);
            if (existing is not null)
            {
                if (existing.Amount != r.Amount || existing.TransactionType != PaymentTransactionType.Charge)
                    return Conflict("Idempotency key reused with different payment details.");
                // Ledger was recorded by the winning request — mark this operation reconciled.
                if (operation is not null)
                {
                    operation.Status = PaymentOperationStatus.Reconciled;
                    operation.ReconciliationNote = "Ledger row recorded by a concurrent request with the same idempotency key.";
                    operation.UpdatedAt = DateTime.UtcNow;
                    await db.SaveChangesAsync();
                }
                return Ok();
            }
            // The ledger row could NOT be saved and it is NOT an idempotency race: this is an
            // unrelated database failure. If the provider already succeeded, the operation requires
            // reconciliation rather than a silent retry.
            if (operation is not null)
            {
                operation.Status = PaymentOperationStatus.RequiresReconciliation;
                operation.FailureReason = "Ledger save failed after provider charge; reconciliation required.";
                operation.UpdatedAt = DateTime.UtcNow;
                await db.SaveChangesAsync();
            }
            return StatusCode(500, "A database error occurred while recording the payment. Please retry; the charge may require reconciliation.");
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
        var existingRefund = await db.Payments.FirstOrDefaultAsync(x => x.IdempotencyKey == scopedKey);
        if (existingRefund is not null)
        {
            if (existingRefund.Amount != r.Amount || existingRefund.TransactionType != PaymentTransactionType.Refund)
                return Conflict("Idempotency key reused with different refund details.");
            return Ok();
        }
        var charges = await db.Payments.Where(x => x.BookingId == r.BookingId && x.TransactionType == PaymentTransactionType.Charge && x.Status == PaymentStatus.Completed).SumAsync(x => x.Amount);
        var refunded = await db.Payments.Where(x => x.BookingId == r.BookingId && x.TransactionType == PaymentTransactionType.Refund && x.Status == PaymentStatus.Completed).SumAsync(x => x.Amount);
        var net = Math.Max(0m, charges - refunded);
        if (r.Amount > net) return BadRequest("Refund amount exceeds net completed charges."); // cannot refund more than charged; not based on client claims
        await using var tx = await db.Database.BeginTransactionAsync();
        PaymentOperation? operation = null;
        try
        {
            var correlationId = Guid.NewGuid().ToString("N");
            operation = new PaymentOperation
            {
                OperationKey = scopedKey, CorrelationId = correlationId, BookingId = r.BookingId,
                TransactionType = PaymentTransactionType.Refund, Amount = r.Amount,
                Status = PaymentOperationStatus.Pending
            };
            db.PaymentOperations.Add(operation);
            await db.SaveChangesAsync();
            var inFlight = await db.Payments.FirstOrDefaultAsync(x => x.IdempotencyKey == scopedKey);
            if (inFlight is not null)
            {
                await tx.CommitAsync();
                if (inFlight.Amount != r.Amount || inFlight.TransactionType != PaymentTransactionType.Refund)
                    return Conflict("Idempotency key reused with different refund details.");
                return Ok();
            }
            var result = await payments.RefundAsync(new PaymentRequest(r.Amount, scopedKey, "****", PaymentTransactionType.Refund));
            if (!result.Success)
            {
                operation.Status = PaymentOperationStatus.Failed;
                operation.FailureReason = result.FailureReason;
                operation.UpdatedAt = DateTime.UtcNow;
                await db.SaveChangesAsync();
                await tx.RollbackAsync();
                return BadRequest(result.FailureReason);
            }
            operation.Status = PaymentOperationStatus.ProviderSucceeded;
            operation.ProviderTransactionId = result.GatewayTransactionId;
            operation.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            db.Payments.Add(new Payment { BookingId = r.BookingId, Amount = r.Amount, CreditCardNumberMasked = "****", TransactionType = PaymentTransactionType.Refund, Status = PaymentStatus.Completed,
                IdempotencyKey = scopedKey, GatewayTransactionId = result.GatewayTransactionId, FailureReason = result.FailureReason });
            await db.SaveChangesAsync();
            operation.Status = PaymentOperationStatus.LedgerRecorded;
            operation.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Ok();
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException)
        {
            await tx.RollbackAsync();
            // A concurrent request with the same key won the race. The ledger row is the
            // source of truth: load it and compare the stored operation details with this request.
            var existing = await db.Payments.FirstOrDefaultAsync(x => x.IdempotencyKey == scopedKey);
            if (existing is not null)
            {
                if (existing.Amount != r.Amount || existing.TransactionType != PaymentTransactionType.Refund)
                    return Conflict("Idempotency key reused with different refund details.");
                if (operation is not null)
                {
                    operation.Status = PaymentOperationStatus.Reconciled;
                    operation.ReconciliationNote = "Ledger row recorded by a concurrent request with the same idempotency key.";
                    operation.UpdatedAt = DateTime.UtcNow;
                    await db.SaveChangesAsync();
                }
                return Ok();
            }
            if (operation is not null)
            {
                operation.Status = PaymentOperationStatus.RequiresReconciliation;
                operation.FailureReason = "Ledger save failed after provider refund; reconciliation required.";
                operation.UpdatedAt = DateTime.UtcNow;
                await db.SaveChangesAsync();
            }
            return StatusCode(500, "A database error occurred while recording the refund. Please retry; the refund may require reconciliation.");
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
