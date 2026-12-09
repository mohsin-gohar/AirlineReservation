using AirlineReservation.Data;
using AirlineReservation.Models;
using AirlineReservation.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Controllers;

public class FlightController(ApplicationDbContext db, FlightSearchService flightSearch) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Search(string? originText = null, string? destinationText = null)
    {
        ViewBag.Cities = await db.Cities.AsNoTracking().OrderBy(x => x.CityName).ToListAsync();
        ViewBag.SeatClasses = await db.SeatClasses.AsNoTracking().OrderBy(x => x.Name).ToListAsync();
        // Destination cards link here with a route hint so the search form opens pre-filled
        // instead of asking the traveler to retype the airport they just picked.
        return View(new FlightSearchViewModel
        {
            DepartureDate = DateTime.Today,
            TripType = TripType.OneWay,
            Adults = 1,
            SeatClassId = FlightSearchService.EconomySeatClassId,
            OriginText = string.IsNullOrWhiteSpace(originText) ? null : originText.Trim(),
            DestinationText = string.IsNullOrWhiteSpace(destinationText) ? null : destinationText.Trim()
        });
    }

    [HttpGet]
    public async Task<IActionResult> Results(FlightSearchViewModel model)
    {
        var cities = await db.Cities.AsNoTracking().OrderBy(x => x.CityName).ToListAsync();
        var seatClasses = await db.SeatClasses.AsNoTracking().OrderBy(x => x.Name).ToListAsync();
        ViewBag.Cities = cities;
        ViewBag.SeatClasses = seatClasses;

        if (model.DepartureDate < DateTime.Today) ModelState.AddModelError("DepartureDate", "Departure date cannot be in the past.");
        if (model.DepartureDate > DateTime.Today.AddDays(FlightSearchService.MaxSearchHorizonDays)) ModelState.AddModelError("DepartureDate", $"Departure date cannot be further than {FlightSearchService.MaxSearchHorizonDays} days ahead.");
        if (model.TripType == TripType.RoundTrip && !model.ReturnDate.HasValue) ModelState.AddModelError("ReturnDate", "Return date is required for round trips.");
        if (model.ReturnDate.HasValue && model.ReturnDate.Value.Date < model.DepartureDate.Date) ModelState.AddModelError("ReturnDate", "Return date cannot be earlier than the departure date.");
        if (model.TripType == TripType.OneWay && model.RangeEndDate.HasValue && model.RangeEndDate.Value.Date < model.DepartureDate.Date) ModelState.AddModelError("RangeEndDate", "The date range end cannot be earlier than the departure date.");

        // Server-side passenger validation (client-side hints are not trusted).
        if (model.Adults < 1) ModelState.AddModelError("Adults", "At least one adult is required.");
        if (model.Adults > 99) ModelState.AddModelError("Adults", "Too many adults.");
        if (model.Children < 0 || model.Children > 99) ModelState.AddModelError("Children", "Invalid number of children.");
        if (model.Seniors < 0 || model.Seniors > 99) ModelState.AddModelError("Seniors", "Invalid number of seniors.");
        if (model.Adults + model.Children + model.Seniors > 99) ModelState.AddModelError("Adults", "Total travelers cannot exceed 99.");

        if (!ModelState.IsValid) return View("Search", model);

        // City resolution: direct id selection wins, otherwise text based lookup with ambiguity handling.
        var originId = model.OriginCityId;
        if (originId <= 0)
        {
            var originMatches = await flightSearch.ResolveCitiesAsync(model.OriginText ?? string.Empty);
            if (originMatches.Count == 0) { ModelState.AddModelError("OriginText", "No city matched the origin entered. Please check the spelling."); return View("Search", model); }
            if (originMatches.Count > 1) { ViewBag.OriginSuggestions = originMatches; ModelState.AddModelError("OriginText", "Multiple cities matched the origin. Please select the correct one."); return View("Search", model); }
            originId = originMatches[0].CityId;
        }

        var destinationId = model.DestinationCityId;
        if (destinationId <= 0)
        {
            var destinationMatches = await flightSearch.ResolveCitiesAsync(model.DestinationText ?? string.Empty);
            if (destinationMatches.Count == 0) { ModelState.AddModelError("DestinationText", "No city matched the destination entered. Please check the spelling."); return View("Search", model); }
            if (destinationMatches.Count > 1) { ViewBag.DestinationSuggestions = destinationMatches; ModelState.AddModelError("DestinationText", "Multiple cities matched the destination. Please select the correct one."); return View("Search", model); }
            destinationId = destinationMatches[0].CityId;
        }

        var origin = await db.Cities.AsNoTracking().FirstOrDefaultAsync(x => x.CityId == originId);
        var destination = await db.Cities.AsNoTracking().FirstOrDefaultAsync(x => x.CityId == destinationId);
        var servicedIds = await flightSearch.ServicedCityIdsAsync();
        if (!servicedIds.Contains(originId)) { var n = await flightSearch.FindNearestServicedCityAsync(originId); ModelState.AddModelError("OriginText", $"The origin city '{origin?.CityName}' is not serviced. Nearest serviced city: {n?.CityName ?? "none"} ({n?.DistanceToNearestServicedCity ?? 0} km away)."); return View("Search", model); }
        if (!servicedIds.Contains(destinationId)) { var n = await flightSearch.FindNearestServicedCityAsync(destinationId); ModelState.AddModelError("DestinationText", $"The destination city '{destination?.CityName}' is not serviced. Nearest serviced city: {n?.CityName ?? "none"} ({n?.DistanceToNearestServicedCity ?? 0} km away)."); return View("Search", model); }
        // Same rule as the API: identical origin and destination is invalid.
        if (originId == destinationId) { ModelState.AddModelError("DestinationText", "Origin and destination must differ."); return View("Search", model); }

        var seatClassId = model.SeatClassId > 0 ? model.SeatClassId : FlightSearchService.EconomySeatClassId;
        var travelers = Math.Max(1, model.TravelerCount);
        var rangeEnd = model.TripType == TripType.OneWay && model.RangeEndDate.HasValue ? model.RangeEndDate : null;

        var onward = await flightSearch.SearchAsync(originId, destinationId, model.DepartureDate, rangeEnd, seatClassId, travelers, model.Adults, model.Children, model.Seniors);
        var returnFlights = model.TripType == TripType.RoundTrip && model.ReturnDate.HasValue
            ? await flightSearch.SearchAsync(destinationId, originId, model.ReturnDate.Value, null, seatClassId, travelers, model.Adults, model.Children, model.Seniors)
            : new List<Models.FlightItinerary>();
        // Carry the search context onto every card so the booking link keeps cabin and trip type.
        foreach (var itinerary in onward) itinerary.TripType = model.TripType;
        foreach (var itinerary in returnFlights) { itinerary.TripType = TripType.RoundTrip; itinerary.IsReturnLeg = true; }

        var results = new FlightSearchResultsViewModel
        {
            OriginCityId = originId,
            DestinationCityId = destinationId,
            OriginCity = origin?.CityName,
            DestinationCity = destination?.CityName,
            DepartureDate = model.DepartureDate,
            ReturnDate = model.ReturnDate,
            TripType = model.TripType,
            Adults = model.Adults,
            Children = model.Children,
            Seniors = model.Seniors,
            SeatClassId = seatClassId,
            Flights = onward,
            ReturnFlights = returnFlights,
            CancellationRules = await flightSearch.GetCancellationRulesAsync()
        };
        return View(results);
    }

    public async Task<IActionResult> Details(int id)
    {
        var flight = await db.Flights.AsNoTracking().Include(x => x.OriginCity).Include(x => x.DestinationCity).Include(x => x.OriginAirport).Include(x => x.DestinationAirport).SingleOrDefaultAsync(x => x.FlightId == id);
        return flight is null ? NotFound() : View(flight);
    }

    // Flight Status — public lookup by flight number and date.
    public IActionResult Status() => View(new FlightStatusViewModel());
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Status(FlightStatusViewModel model)
    {
        var number = model.FlightNumber?.Trim().ToUpperInvariant() ?? "";
        if (number.Length < 3) ModelState.AddModelError("FlightNumber", "Enter a valid flight number, e.g. AR101.");
        if (model.FlightDate is null) ModelState.AddModelError("FlightDate", "Choose a departure date.");
        Flight? flight = null;
        if (ModelState.IsValid)
        {
            var date = (model.FlightDate ?? DateTime.Today).Date;
            flight = await db.Flights.AsNoTracking().Include(x => x.OriginAirport).Include(x => x.DestinationAirport).Include(x => x.OriginCity).Include(x => x.DestinationCity)
                .FirstOrDefaultAsync(x => x.FlightNumber == number && x.DepartureDate.Date == date);
            if (flight is null) ModelState.AddModelError("", $"No flight {number} was scheduled for {(model.FlightDate ?? DateTime.Today).ToString("MMMM d, yyyy")}.");
        }
        model.FlightNumber = number;
        model.Flight = flight;
        return View(model);
    }
}
