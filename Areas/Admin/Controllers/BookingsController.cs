using AirlineReservation.Data;
using AirlineReservation.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Areas.Admin.Controllers;

[Area("Admin")]
[AdminAuthorize(UserRole.Admin, UserRole.Clerk)]
public class BookingsController(ApplicationDbContext db) : Controller
{
    public async Task<IActionResult> Index() => View(await db.Bookings.Include(x => x.User).Include(x => x.Flight).ThenInclude(f => f.OriginCity).Include(x => x.Flight).ThenInclude(f => f.DestinationCity).OrderByDescending(x => x.BookingDate).ToListAsync());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> OverrideStatus(int id, BookingStatus newStatus)
    {
        var booking = await db.Bookings.Include(x => x.Flight).FirstOrDefaultAsync(x => x.BookingId == id);
        if (booking is null) return NotFound();

        var oldStatus = booking.BookingStatus;
        if (oldStatus == newStatus) return RedirectToAction(nameof(Index));
        var seats = booking.PassengerCount;
        if (oldStatus == BookingStatus.Active && newStatus == BookingStatus.Cancelled)
        {
            booking.Flight.EconomySeats += seats;
            booking.CancellationNumber ??= $"CAN-{DateTime.UtcNow:HHmmssfff}";
        }
        else if (oldStatus == BookingStatus.Cancelled && newStatus == BookingStatus.Active)
        {
            // Reinstating a cancelled booking must re-reserve inventory or it will oversell.
            if (booking.Flight.EconomySeats < seats)
            {
                TempData["Error"] = "Not enough economy seats to reinstate this booking.";
                return RedirectToAction(nameof(Index));
            }
            booking.Flight.EconomySeats -= seats;
            booking.CancellationNumber = null;
        }
        booking.BookingStatus = newStatus;
        booking.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        TempData["Message"] = $"Booking {(booking.ConfirmationNumber ?? booking.BlockingNumber)} status updated to {newStatus}.";

        return RedirectToAction(nameof(Index));
    }
}
