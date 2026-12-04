using AirlineReservation.Data;
using AirlineReservation.Models;
using AirlineReservation.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Areas.Admin.Controllers;

[Area("Admin")]
[AdminAuthorize(UserRole.Admin, UserRole.Clerk)]
public class BookingsController(ApplicationDbContext db, ReservationService reservations) : Controller
{
    public async Task<IActionResult> Index() => View(await db.Bookings.Include(x => x.User).Include(x => x.Flight).ThenInclude(f => f.OriginCity).Include(x => x.Flight).ThenInclude(f => f.DestinationCity).OrderByDescending(x => x.BookingDate).ToListAsync());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> OverrideStatus(int id, BookingStatus newStatus)
    {
        var booking = await db.Bookings.FirstOrDefaultAsync(x => x.BookingId == id);
        if (booking is null) return NotFound();
        // Delegate to the authoritative, itinerary-aware service so a round-trip / connecting
        // journey is cancelled or reinstated as a whole with consistent inventory and refunds.
        var actor = $"admin#{HttpContext.Session.GetInt32("UserId") ?? 0}";
        var result = await reservations.OverrideStatusAsync(id, newStatus, actor);
        TempData[result.Success ? "Message" : "Error"] = result.Message;
        return RedirectToAction(nameof(Index));
    }
}
