using AirlineReservation.Data;
using AirlineReservation.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Areas.Admin.Controllers;

[Area("Admin")]
[AdminAuthorize]
public class FlightsController(ApplicationDbContext db) : Controller
{
    private async Task LoadCitiesAsync() => ViewBag.Cities = await db.Cities.OrderBy(x => x.CityName).ToListAsync();

    public async Task<IActionResult> Index() => View(await db.Flights.AsNoTracking()
        .Include(x => x.OriginCity).Include(x => x.DestinationCity)
        .OrderBy(x => x.DepartureDate).ThenBy(x => x.DepartureTime)
        .ToListAsync());

    public async Task<IActionResult> Create()
    {
        await LoadCitiesAsync();
        return View(new Flight { DepartureDate = DateTime.Today.AddDays(7), DepartureTime = new TimeSpan(9, 0, 0), ArrivalTime = new TimeSpan(11, 0, 0) });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Flight flight)
    {
        Normalize(flight);
        await ValidateFlightAsync(flight, isNew: true);
        if (!ModelState.IsValid) { await LoadCitiesAsync(); return View(flight); }
        try
        {
            db.Add(flight);
            await db.SaveChangesAsync();
            TempData["Message"] = $"Flight {flight.FlightNumber} created.";
            return RedirectToAction(nameof(Index));
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError(nameof(flight.FlightNumber), "That flight number already exists.");
            await LoadCitiesAsync();
            return View(flight);
        }
    }

    public async Task<IActionResult> Edit(int id)
    {
        var flight = await db.Flights.FindAsync(id);
        if (flight is null) return NotFound();
        await LoadCitiesAsync();
        return View(flight);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Flight flight)
    {
        var existing = await db.Flights.FindAsync(flight.FlightId);
        if (existing is null) return NotFound();

        Normalize(flight);
        await ValidateFlightAsync(flight, isNew: false);
        if (!ModelState.IsValid) { await LoadCitiesAsync(); return View(flight); }

        // Copy only the editable fields so airport assignments and audit columns set
        // elsewhere are never wiped by a form that does not post them.
        existing.FlightNumber = flight.FlightNumber;
        existing.OriginCityId = flight.OriginCityId;
        existing.DestinationCityId = flight.DestinationCityId;
        existing.DepartureDate = flight.DepartureDate;
        existing.DepartureTime = flight.DepartureTime;
        existing.ArrivalTime = flight.ArrivalTime;
        existing.Duration = flight.Duration;
        existing.EconomySeats = flight.EconomySeats;
        existing.BusinessSeats = flight.BusinessSeats;
        existing.TicketPrice = flight.TicketPrice;
        existing.FlightStatus = flight.FlightStatus;

        try
        {
            await db.SaveChangesAsync();
            TempData["Message"] = $"Flight {existing.FlightNumber} updated.";
        }
        catch (DbUpdateConcurrencyException)
        {
            TempData["Error"] = "The flight was modified by someone else. Reload and try again.";
        }
        catch (DbUpdateException)
        {
            TempData["Error"] = "That flight number is already used by another flight.";
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var flight = await db.Flights.FindAsync(id);
        if (flight is null) return NotFound();
        try
        {
            db.Remove(flight);
            await db.SaveChangesAsync();
            TempData["Message"] = $"Flight {flight.FlightNumber} deleted.";
        }
        catch (DbUpdateException)
        {
            TempData["Error"] = $"Cannot delete flight {flight.FlightNumber}: bookings reference it. Cancel those bookings first.";
        }
        return RedirectToAction(nameof(Index));
    }

    private void Normalize(Flight flight)
    {
        flight.FlightNumber = (flight.FlightNumber ?? string.Empty).Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(flight.Duration))
        {
            var arrival = flight.ArrivalTime < flight.DepartureTime ? flight.ArrivalTime.Add(TimeSpan.FromDays(1)) : flight.ArrivalTime;
            var span = arrival - flight.DepartureTime;
            flight.Duration = $"{(int)span.TotalHours}h {span.Minutes:00}m";
            // The value is derived, so drop the "field is required" binding error.
            ModelState.Remove(nameof(Flight.Duration));
        }
    }

    private async Task ValidateFlightAsync(Flight flight, bool isNew)
    {
        if (flight.OriginCityId <= 0) ModelState.AddModelError(nameof(flight.OriginCityId), "Choose an origin city.");
        if (flight.DestinationCityId <= 0) ModelState.AddModelError(nameof(flight.DestinationCityId), "Choose a destination city.");
        if (flight.OriginCityId == flight.DestinationCityId) ModelState.AddModelError(nameof(flight.DestinationCityId), "Destination must differ from origin.");
        if (await db.Flights.AnyAsync(x => x.FlightNumber == flight.FlightNumber && (isNew || x.FlightId != flight.FlightId)))
            ModelState.AddModelError(nameof(flight.FlightNumber), "That flight number already exists.");
        if (flight.DepartureDate.Date < DateTime.Today) ModelState.AddModelError(nameof(flight.DepartureDate), "Departure date cannot be in the past.");
        if (flight.EconomySeats <= 0 && flight.BusinessSeats <= 0) ModelState.AddModelError(nameof(flight.EconomySeats), "Provide at least one seat.");
        if (flight.TicketPrice <= 0) ModelState.AddModelError(nameof(flight.TicketPrice), "Ticket price must be greater than zero.");
        if (flight.DepartureTime == flight.ArrivalTime) ModelState.AddModelError(nameof(flight.ArrivalTime), "Arrival time must differ from departure time.");
    }
}
