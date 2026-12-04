using AirlineReservation.Data;
using AirlineReservation.Models;
using AirlineReservation.Areas.Admin;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Areas.Admin.Controllers;

[Area("Admin")]
// Session-based gate, consistent with the rest of the MVC Admin area. The previous
// [Authorize(Policy = "AdminClerk")] used the JWT/role claim path, which a session-authenticated
// MVC Admin/Clerk could not satisfy — locking legitimate operators out of Reports.
[AdminAuthorize(UserRole.Admin, UserRole.Clerk)]
public class ReportsController(ApplicationDbContext db) : Controller
{
    public async Task<IActionResult> Index()
    {
        var totalFlights = await db.Flights.CountAsync();
        var activeBookings = await db.Bookings.CountAsync(x => x.BookingStatus == BookingStatus.Active);
        var blocked = await db.Bookings.CountAsync(x => x.BookingStatus == BookingStatus.Active && x.BookingType == BookingType.Blocked);
        var cancelled = await db.Bookings.CountAsync(x => x.BookingStatus == BookingStatus.Cancelled);
        var registeredUsers = await db.Users.CountAsync(x => x.Role == UserRole.RegisteredUser || x.Role == UserRole.Admin || x.Role == UserRole.Clerk);
        // Revenue is derived from the completed PAYMENT LEDGER, never by summing per-leg booking totals.
        // For round-trip / connecting journeys the primary booking already carries the combined charge and
        // the other legs carry their own leg fare, so summing Booking.TotalPrice would double-count revenue.
        var grossCharges = await db.Payments
            .Where(x => x.TransactionType == PaymentTransactionType.Charge && x.Status == PaymentStatus.Completed)
            .SumAsync(x => (decimal?)x.Amount) ?? 0m;
        var refunds = await db.Payments
            .Where(x => x.TransactionType == PaymentTransactionType.Refund && x.Status == PaymentStatus.Completed)
            .SumAsync(x => (decimal?)x.Amount) ?? 0m;
        var netRevenue = grossCharges - refunds;
        var economySeats = await db.Flights.SumAsync(x => x.EconomySeats);
        var businessSeats = await db.Flights.SumAsync(x => x.BusinessSeats);

        return View(new ReportsViewModel(totalFlights, activeBookings, blocked, cancelled, registeredUsers, grossCharges, refunds, netRevenue, economySeats, businessSeats));
    }
}

public record ReportsViewModel(
    int TotalFlights, int ActiveBookings, int Blocked, int Cancelled, int RegisteredUsers,
    decimal GrossCharges, decimal Refunds, decimal NetRevenue, int EconomySeats, int BusinessSeats);
