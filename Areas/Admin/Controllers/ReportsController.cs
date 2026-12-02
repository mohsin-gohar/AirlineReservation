using AirlineReservation.Data;
using AirlineReservation.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Policy = "AdminClerk")]
public class ReportsController(ApplicationDbContext db) : Controller
{
    public async Task<IActionResult> Index()
    {
        var totalFlights = await db.Flights.CountAsync();
        var activeBookings = await db.Bookings.CountAsync(x => x.BookingStatus == BookingStatus.Active);
        var blocked = await db.Bookings.CountAsync(x => x.BookingStatus == BookingStatus.Active && x.BookingType == BookingType.Blocked);
        var cancelled = await db.Bookings.CountAsync(x => x.BookingStatus == BookingStatus.Cancelled);
        var registeredUsers = await db.Users.CountAsync(x => x.Role == UserRole.RegisteredUser || x.Role == UserRole.Admin || x.Role == UserRole.Clerk);
        var revenue = await db.Bookings.Where(x => x.BookingType == BookingType.Confirmed && x.BookingStatus == BookingStatus.Active).SumAsync(x => (decimal?)x.TotalPrice) ?? 0m;
        var refunds = await db.Payments.Where(x => x.TransactionType == PaymentTransactionType.Refund && x.Status == PaymentStatus.Completed).SumAsync(x => (decimal?)x.Amount) ?? 0m;
        var economySeats = await db.Flights.SumAsync(x => x.EconomySeats);
        var businessSeats = await db.Flights.SumAsync(x => x.BusinessSeats);

        return View(new ReportsViewModel(totalFlights, activeBookings, blocked, cancelled, registeredUsers, revenue, refunds, economySeats, businessSeats));
    }
}

public record ReportsViewModel(
    int TotalFlights, int ActiveBookings, int Blocked, int Cancelled, int RegisteredUsers,
    decimal Revenue, decimal Refunds, int EconomySeats, int BusinessSeats);
