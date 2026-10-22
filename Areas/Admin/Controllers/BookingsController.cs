using AirlineReservation.Data;
using AirlineReservation.Models;
using AirlineReservation.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Areas.Admin.Controllers;

[Area("Admin")]
[AdminAuthorize]
public class BookingsController(ApplicationDbContext db, ReservationService reservations) : Controller
{
    public async Task<IActionResult> Index() => View(await db.Bookings.AsNoTracking()
        .Include(x => x.User)
        .Include(x => x.Flight).ThenInclude(f => f.OriginCity)
        .Include(x => x.Flight).ThenInclude(f => f.DestinationCity)
        .OrderByDescending(x => x.BookingDate)
        .ToListAsync());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> OverrideStatus(int id, BookingStatus newStatus)
    {
        var result = await reservations.SetStatusAsync(id, newStatus);
        TempData[result.Success ? "Message" : "Error"] = result.Message;
        return RedirectToAction(nameof(Index));
    }
}
