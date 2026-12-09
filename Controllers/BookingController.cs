using AirlineReservation.Data;
using AirlineReservation.Models;
using AirlineReservation.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
namespace AirlineReservation.Controllers;
public class BookingController(ApplicationDbContext db, ReservationService reservations, FlightSearchService flightSearch, SeatMapService seatMap, PromoCodeService promoService) : Controller
{
    private int? UserId => HttpContext.Session.GetInt32("UserId");
    private IActionResult Login() => RedirectToAction("Login", "Account");

    private async Task<Flight?> GetFlightAsync(int flightId) =>
        await db.Flights
            .Include(x => x.OriginCity).Include(x => x.DestinationCity)
            .Include(x => x.OriginAirport).Include(x => x.DestinationAirport)
            .SingleOrDefaultAsync(x => x.FlightId == flightId);

    // Populates the journey view data (ordered connecting legs, the selected return flight and,
    // when a return date is known, the return alternatives) so EVERY render path — initial GET,
    // validation error re-render and unavailable-return re-render — shows the complete journey
    // instead of only the outbound flight. Never trusts client-supplied itinerary data.
    private async Task PopulateJourneyViewDataAsync(BookingRequest request, Flight flight, DateTime? returnDate = null)
    {
        if (request.LegFlightIds is { Count: > 1 })
        {
            var legs = new List<Flight>();
            foreach (var id in request.LegFlightIds)
            {
                var leg = await GetFlightAsync(id);
                if (leg is not null) legs.Add(leg);
            }
            ViewBag.Legs = legs;
        }
        if (request.ReturnFlightId.HasValue)
        {
            var returnFlight = await GetFlightAsync(request.ReturnFlightId.Value);
            if (returnFlight is not null) ViewBag.ReturnFlight = returnFlight;
        }
        if (request.TripType == TripType.RoundTrip && returnDate.HasValue)
        {
            ViewBag.ReturnDate = returnDate.Value;
            ViewBag.ReturnFlights = await flightSearch.SearchAsync(
                flight.DestinationCityId, flight.OriginCityId, returnDate.Value, null,
                request.SeatClassId, request.PassengerCount,
                request.NumberOfAdults, request.NumberOfChildren, request.NumberOfSeniors);
        }
        ViewBag.SeatMap = await seatMap.GetMapAsync(flight.FlightId, request.SeatClassId);
    }

    // Step 2 of 4 — passenger details (Stitch "Passenger Telemetry & Travel Documents").
    public async Task<IActionResult> Create(int flightId, int adults = 1, int children = 0, int seniors = 0, int seatClassId = 0, TripType tripType = TripType.OneWay, DateTime? returnDate = null, int? returnFlightId = null, string? legFlightIds = null)
    {
        if (UserId is null) return Login();
        var flight = await GetFlightAsync(flightId);
        if (flight is null) return NotFound();
        if (flight.FlightStatus != FlightStatus.Scheduled)
        {
            TempData["Error"] = $"Flight {flight.FlightNumber} is {flight.FlightStatus.ToString().ToLowerInvariant()} and cannot be booked.";
            return RedirectToAction("Results", "Flight", new { OriginCityId = flight.OriginCityId, DestinationCityId = flight.DestinationCityId, DepartureDate = flight.DepartureDate.ToString("yyyy-MM-dd"), Adults = adults, Children = children, Seniors = seniors, SeatClassId = seatClassId, TripType = tripType });
        }
        var request = BuildRequest(flightId, adults, children, seniors, seatClassId, tripType, returnFlightId, legFlightIds);
        // Carry the requested return date so every later step can re-validate the exact date server-side.
        request.ReturnDate = returnDate;
        // Connecting journey: verify inventory on every leg before showing the passenger step.
        if (request.LegFlightIds is { Count: > 1 })
        {
            var connectingLegs = new List<Flight>();
            foreach (var id in request.LegFlightIds)
            {
                var leg = await GetFlightAsync(id);
                if (leg is null || leg.FlightStatus != FlightStatus.Scheduled || leg.Departure <= DateTime.Now)
                {
                    TempData["Error"] = "A flight in the connecting journey is no longer available. Please search again.";
                    return RedirectToAction("Results", "Flight", new { OriginCityId = flight.OriginCityId, DestinationCityId = flight.DestinationCityId, DepartureDate = flight.DepartureDate.ToString("yyyy-MM-dd"), Adults = adults, Children = children, Seniors = seniors, SeatClassId = seatClassId, TripType = tripType });
                }
                if (!FareCalculator.SeatsAvailable(leg, request.SeatClassId, request.PassengerCount))
                {
                    TempData["Error"] = $"Only {FareCalculator.SeatsFor(leg, request.SeatClassId)} {request.SeatClassName.ToLowerInvariant()} seat(s) remain on flight {leg.FlightNumber}. Please adjust your search.";
                    return RedirectToAction("Results", "Flight", new { OriginCityId = flight.OriginCityId, DestinationCityId = flight.DestinationCityId, DepartureDate = flight.DepartureDate.ToString("yyyy-MM-dd"), Adults = adults, Children = children, Seniors = seniors, SeatClassId = request.SeatClassId, TripType = tripType });
                }
                connectingLegs.Add(leg);
                request.FarePerTraveler += await FareCalculator.GetFareAsync(db, leg, request.SeatClassId);
            }
            ViewBag.Legs = connectingLegs;
            ViewBag.SeatMap = await seatMap.GetMapAsync(flight.FlightId, request.SeatClassId);
            return View((request, flight));
        }
        if (!FareCalculator.SeatsAvailable(flight, request.SeatClassId, request.PassengerCount))
        {
            TempData["Error"] = $"Only {FareCalculator.SeatsFor(flight, request.SeatClassId)} {request.SeatClassName.ToLowerInvariant()} seat(s) remain on this flight. Please adjust your search.";
            return RedirectToAction("Results", "Flight", new { OriginCityId = flight.OriginCityId, DestinationCityId = flight.DestinationCityId, DepartureDate = flight.DepartureDate.ToString("yyyy-MM-dd"), Adults = adults, Children = children, Seniors = seniors, SeatClassId = request.SeatClassId, TripType = tripType });
        }
        request.FarePerTraveler = await FareCalculator.GetFareAsync(db, flight, request.SeatClassId);
        // Round-trip: offer the return legs for the return date so the traveller picks both directions
        // before the passenger step. A pre-selected return card id is validated and priced here.
        if (request.ReturnFlightId.HasValue)
        {
            var returnFlight = await GetFlightAsync(request.ReturnFlightId.Value);
            // A valid return leg must: exist, be scheduled, differ from the onward, depart after it,
            // swap origin/destination (return direction), fall on the requested return date (when
            // known) and have enough cabin inventory. Anything else drops the stale selection.
            var returnValid = returnFlight is not null
                && returnFlight.FlightStatus == FlightStatus.Scheduled
                && returnFlight.FlightId != flight.FlightId
                && returnFlight.Departure > flight.Departure
                && returnFlight.OriginCityId == flight.DestinationCityId
                && returnFlight.DestinationCityId == flight.OriginCityId
                && (!returnDate.HasValue || returnFlight.DepartureDate.Date == returnDate.Value.Date)
                && FareCalculator.SeatsAvailable(returnFlight, request.SeatClassId, request.PassengerCount);
            if (!returnValid)
            {
                request.ReturnFlightId = null; // drop an invalid/expired/mis-routed return selection
                request.ReturnFarePerTraveler = 0m;
            }
            else
            {
                request.ReturnFarePerTraveler = await FareCalculator.GetFareAsync(db, returnFlight!, request.SeatClassId);
                ViewBag.ReturnFlight = returnFlight;
            }
        }
        if (request.TripType == TripType.RoundTrip && returnDate.HasValue)
        {
            ViewBag.ReturnDate = returnDate.Value;
            ViewBag.ReturnFlights = await flightSearch.SearchAsync(flight.DestinationCityId, flight.OriginCityId, returnDate.Value, null, request.SeatClassId, request.PassengerCount, request.NumberOfAdults, request.NumberOfChildren, request.NumberOfSeniors);
        }
        ViewBag.SeatMap = await seatMap.GetMapAsync(flight.FlightId, request.SeatClassId);
        return View((request, flight));
    }

    private static BookingRequest BuildRequest(int flightId, int adults, int children, int seniors, int seatClassId, TripType tripType, int? returnFlightId = null, string? legFlightIds = null)
    {
        var request = new BookingRequest
        {
            FlightId = flightId,
            ReturnFlightId = returnFlightId,
            NumberOfAdults = Math.Clamp(adults, 1, 99),
            NumberOfChildren = Math.Clamp(children, 0, 99),
            NumberOfSeniors = Math.Clamp(seniors, 0, 99),
            SeatClassId = NormalizeSeatClass(seatClassId),
            TripType = tripType
        };
        // Connecting journey: parse the ordered leg ids (comma-separated) from the results card.
        if (!string.IsNullOrWhiteSpace(legFlightIds))
        {
            request.LegFlightIds = legFlightIds
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => int.TryParse(s, out var id) ? id : 0)
                .Where(id => id > 0)
                .Distinct()
                .ToList();
            if (request.LegFlightIds.Count == 0) request.LegFlightIds = new List<int> { flightId };
        }
        request.Passengers = PassengerManifest(request);
        return request;
    }

    // Passenger types are derived from the counts server-side instead of trusting posted values.
    private static List<PassengerInput> PassengerManifest(BookingRequest request) =>
        Enumerable.Range(0, request.PassengerCount).Select(i => new PassengerInput
        {
            PassengerType = i < request.NumberOfAdults ? "Adult"
                : i < request.NumberOfAdults + request.NumberOfChildren ? "Child" : "Senior"
        }).ToList();

    private static int NormalizeSeatClass(int seatClassId) =>
        seatClassId == FareCalculator.BusinessSeatClassId ? FareCalculator.BusinessSeatClassId : FareCalculator.EconomySeatClassId;

    // Rejects invalid/taken seat selections and expired/ineligible promo codes BEFORE the review
    // page so the customer fixes them while their passenger details are still on screen.
    private async Task ValidateSeatsAndPromoAsync(BookingRequest request, Flight flight)
    {
        var seatCheck = await seatMap.ValidateAvailabilityAsync(flight, request.SeatClassId, request.PassengerCount, request.SeatNumbers);
        if (!seatCheck.Success) ModelState.AddModelError("", seatCheck.Message);
        if (UserId is int uid && !string.IsNullOrWhiteSpace(request.PromoCode))
        {
            var promo = await promoService.ValidateAsync(request.PromoCode, uid, request.TotalPrice);
            if (!promo.IsValid) ModelState.AddModelError("", promo.Message);
        }
    }

    // Resolves the promo discount for the review page. An ineligible code is removed from the
    // draft (with an explanation) so the final charge can never silently include a bad code.
    private async Task PopulatePromoViewDataAsync(BookingRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.PromoCode)) return;
        if (UserId is not int uid) return;
        var promo = await promoService.ValidateAsync(request.PromoCode, uid, request.TotalPrice);
        if (promo.IsValid)
        {
            request.PromoCode = promo.Promo!.Code;
            ViewBag.PromoDiscount = promo.Discount;
        }
        else
        {
            request.PromoCode = null;
            TempData["Error"] = $"{promo.Message} The promo code was removed.";
        }
    }

    private static bool IsValidIdempotencyKey(string? key) =>
        key is { Length: 32 } && key.All(Uri.IsHexDigit);

    private static string NewIdempotencyKey() => Guid.NewGuid().ToString("N");

    // Validate passenger details, park the draft in session, continue to Block vs Buy.
    // The Create view is a tuple model whose Razor-generated names are "Item1.*" (tuple element
    // names are not preserved by the tag helpers). "Request.*" is also accepted for compatibility.
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> PassengerDetails(
        [Bind(Prefix = "Item1")] BookingRequest item1,
        [Bind(Prefix = "Request")] BookingRequest? legacyRequest = null)
    {
        if (UserId is null) return Login();
        var request = item1.FlightId > 0 ? item1 : (legacyRequest ?? item1);
        if (request.FlightId <= 0) { TempData["Error"] = "Your booking session expired. Please search again."; return RedirectToAction("Search", "Flight"); }
        var flight = await GetFlightAsync(request.FlightId);
        if (flight is null) return NotFound();
        if (flight.FlightStatus != FlightStatus.Scheduled) ModelState.AddModelError("", "This flight is no longer available for booking.");
        if (flight.Departure <= DateTime.Now) ModelState.AddModelError("", "This flight has already departed.");
        if (flight.Departure <= DateTime.Now.AddDays(14)) TempData["BlockNotice"] = "Departure is within 14 days — ticket blocking is disabled for this flight. Purchase is required.";

        // Search context is normalised server-side: unknown cabin ids fall back to Economy and
        // the draft idempotency key must look like a 32-char GUID before it can drive a charge.
        request.SeatClassId = NormalizeSeatClass(request.SeatClassId);
        request.NumberOfAdults = Math.Clamp(request.NumberOfAdults, 1, 99);
        request.NumberOfChildren = Math.Clamp(request.NumberOfChildren, 0, 99);
        request.NumberOfSeniors = Math.Clamp(request.NumberOfSeniors, 0, 99);
        if (!IsValidIdempotencyKey(request.IdempotencyKey)) request.IdempotencyKey = NewIdempotencyKey();
        request.EmergencyContactName = request.EmergencyContactName?.Trim();
        request.EmergencyContactPhone = request.EmergencyContactPhone?.Trim();
        if (request.Passengers.Count > request.PassengerCount) request.Passengers = request.Passengers.Take(request.PassengerCount).ToList();
        while (request.Passengers.Count < request.PassengerCount) request.Passengers.Add(new PassengerInput());
        // Always rebuild the type column from the counts so a child/senior cannot be posted as an adult.
        for (var i = 0; i < request.Passengers.Count; i++)
            request.Passengers[i].PassengerType = i < request.NumberOfAdults ? "Adult"
                : i < request.NumberOfAdults + request.NumberOfChildren ? "Child" : "Senior";
        if (!FareCalculator.SeatsAvailable(flight, request.SeatClassId, request.PassengerCount))
            ModelState.AddModelError("", $"Only {FareCalculator.SeatsFor(flight, request.SeatClassId)} {request.SeatClassName.ToLowerInvariant()} seat(s) remain on this flight. Please adjust your search.");

        // Connecting journey: validate every leg and price the combined fare (skip single-leg/return logic).
        if (request.LegFlightIds is { Count: > 1 })
        {
            request.ReturnFarePerTraveler = 0m;
            request.FarePerTraveler = 0m;
            foreach (var id in request.LegFlightIds)
            {
                var leg = await GetFlightAsync(id);
                if (leg is null) { ModelState.AddModelError("", "A flight in the connecting journey was not found."); continue; }
                if (leg.FlightStatus != FlightStatus.Scheduled) ModelState.AddModelError("", $"Flight {leg.FlightNumber} is no longer available.");
                if (leg.Departure <= DateTime.Now) ModelState.AddModelError("", $"Flight {leg.FlightNumber} has already departed.");
                if (!FareCalculator.SeatsAvailable(leg, request.SeatClassId, request.PassengerCount))
                    ModelState.AddModelError("", $"Only {FareCalculator.SeatsFor(leg, request.SeatClassId)} {request.SeatClassName.ToLowerInvariant()} seat(s) remain on flight {leg.FlightNumber}.");
                request.FarePerTraveler += await FareCalculator.GetFareAsync(db, leg, request.SeatClassId);
            }
            await ValidateSeatsAndPromoAsync(request, flight);
            if (!ModelState.IsValid) { await PopulateJourneyViewDataAsync(request, flight); return View("Create", (request, flight)); }
            HttpContext.Session.SetString("BookingDraft", System.Text.Json.JsonSerializer.Serialize(request));
            return RedirectToAction(nameof(TicketOptions));
        }

        // Round-trip: validate the return leg the same way and price it so the charged total covers both directions.
        if (request.ReturnFlightId.HasValue)
        {
            var returnFlight = await GetFlightAsync(request.ReturnFlightId.Value);
            if (returnFlight is null) ModelState.AddModelError("", "The selected return flight was not found. Please choose another return flight.");
            else if (returnFlight.FlightId == flight.FlightId || returnFlight.Departure <= flight.Arrival) ModelState.AddModelError("", "The return flight must differ from and depart after the onward flight arrives.");
            else if (request.ReturnDate.HasValue && returnFlight.DepartureDate.Date != request.ReturnDate.Value.Date) ModelState.AddModelError("", "The return flight must be on the requested return date.");
            else
            {
                if (returnFlight.FlightStatus != FlightStatus.Scheduled) ModelState.AddModelError("", "The return flight is no longer available.");
                if (returnFlight.Departure <= DateTime.Now) ModelState.AddModelError("", "The return flight has already departed.");
                if (!FareCalculator.SeatsAvailable(returnFlight, request.SeatClassId, request.PassengerCount))
                    ModelState.AddModelError("", $"Only {FareCalculator.SeatsFor(returnFlight, request.SeatClassId)} {request.SeatClassName.ToLowerInvariant()} seat(s) remain on the return flight.");
                request.ReturnFarePerTraveler = await FareCalculator.GetFareAsync(db, returnFlight, request.SeatClassId);
            }
        }
        else request.ReturnFarePerTraveler = 0m;

        request.FarePerTraveler = await FareCalculator.GetFareAsync(db, flight, request.SeatClassId);
        await ValidateSeatsAndPromoAsync(request, flight);
        if (!ModelState.IsValid) { await PopulateJourneyViewDataAsync(request, flight, request.ReturnDate); return View("Create", (request, flight)); }
        HttpContext.Session.SetString("BookingDraft", System.Text.Json.JsonSerializer.Serialize(request));
        return RedirectToAction(nameof(TicketOptions));
    }

    // Step 3 of 4 — Block vs Purchase (Stitch "Choose Ticket Option").
    [HttpGet]
    public async Task<IActionResult> TicketOptions()
    {
        if (UserId is null) return Login();
        var draft = HttpContext.Session.GetString("BookingDraft");
        if (draft is null) return RedirectToAction("Search", "Flight");
        var request = System.Text.Json.JsonSerializer.Deserialize<BookingRequest>(draft);
        if (request is null) return RedirectToAction("Search", "Flight");
        var flight = await GetFlightAsync(request.FlightId);
        if (flight is null) return RedirectToAction("Search", "Flight");
        if (flight.FlightStatus != FlightStatus.Scheduled || flight.Departure <= DateTime.Now)
        {
            HttpContext.Session.Remove("BookingDraft");
            TempData["Error"] = "That flight is no longer available. Please search again.";
            return RedirectToAction("Search", "Flight");
        }
        request.SeatClassId = NormalizeSeatClass(request.SeatClassId);
        if (!IsValidIdempotencyKey(request.IdempotencyKey)) request.IdempotencyKey = NewIdempotencyKey();
        // Connecting journey: re-validate every leg server-side, then keep the authoritative combined fare.
        if (request.LegFlightIds is { Count: > 1 })
        {
            request.ReturnFarePerTraveler = 0m;
            request.FarePerTraveler = 0m;
            foreach (var id in request.LegFlightIds)
            {
                var leg = await GetFlightAsync(id);
                if (leg is null || leg.FlightStatus != FlightStatus.Scheduled || leg.Departure <= DateTime.Now)
                {
                    HttpContext.Session.Remove("BookingDraft");
                    TempData["Error"] = "A flight in the connecting journey is no longer available. Please search again.";
                    return RedirectToAction("Search", "Flight");
                }
                if (!FareCalculator.SeatsAvailable(leg, request.SeatClassId, request.PassengerCount))
                {
                    HttpContext.Session.Remove("BookingDraft");
                    TempData["Error"] = $"Only {FareCalculator.SeatsFor(leg, request.SeatClassId)} {request.SeatClassName.ToLowerInvariant()} seat(s) remain on flight {leg.FlightNumber}. Please adjust your search.";
                    return RedirectToAction("Search", "Flight");
                }
                request.FarePerTraveler += await FareCalculator.GetFareAsync(db, leg, request.SeatClassId);
            }
            await PopulatePromoViewDataAsync(request);
            await PopulateJourneyViewDataAsync(request, flight);
            HttpContext.Session.SetString("BookingDraft", System.Text.Json.JsonSerializer.Serialize(request));
            return View((request, flight));
        }
        request.FarePerTraveler = await FareCalculator.GetFareAsync(db, flight, request.SeatClassId);
        // Round-trip: re-resolve and re-validate the return leg so the review total stays authoritative.
        if (request.ReturnFlightId.HasValue)
        {
            var returnFlight = await GetFlightAsync(request.ReturnFlightId.Value);
            var returnValid = returnFlight is not null
                && returnFlight.FlightStatus == FlightStatus.Scheduled
                && returnFlight.Departure > DateTime.Now
                && returnFlight.FlightId != flight.FlightId
                // Must depart after the onward leg actually ARRIVES (overnight-aware Flight.Arrival),
                // not merely after it departs — identical to ReservationService's authoritative rule.
                && returnFlight.Departure > flight.Arrival
                // The selected return flight must fall on the exact requested return date.
                && (!request.ReturnDate.HasValue || returnFlight.DepartureDate.Date == request.ReturnDate.Value.Date)
                && returnFlight.OriginCityId == flight.DestinationCityId
                && returnFlight.DestinationCityId == flight.OriginCityId
                && FareCalculator.SeatsAvailable(returnFlight, request.SeatClassId, request.PassengerCount);
            if (!returnValid)
            {
                // Drop the stale return selection and send the traveller back to re-pick it.
                request.ReturnFlightId = null;
                request.ReturnFarePerTraveler = 0m;
                HttpContext.Session.SetString("BookingDraft", System.Text.Json.JsonSerializer.Serialize(request));
                TempData["Error"] = "The selected return flight is no longer valid for this journey. Please choose another return flight.";
                return RedirectToAction("Create", new
                {
                    flightId = flight.FlightId,
                    adults = request.NumberOfAdults,
                    children = request.NumberOfChildren,
                    seniors = request.NumberOfSeniors,
                    seatClassId = request.SeatClassId,
                    tripType = request.TripType
                });
            }
            request.ReturnFarePerTraveler = await FareCalculator.GetFareAsync(db, returnFlight!, request.SeatClassId);
        }
        else request.ReturnFarePerTraveler = 0m;
        await PopulatePromoViewDataAsync(request);
        await PopulateJourneyViewDataAsync(request, flight);
        // Refresh the draft so the fare and sanitised fields remain authoritative for the final submit.
        HttpContext.Session.SetString("BookingDraft", System.Text.Json.JsonSerializer.Serialize(request));
        return View((request, flight));
    }

    [HttpPost, ValidateAntiForgeryToken] public async Task<IActionResult> Block() => await Save(true);
    [HttpPost, ValidateAntiForgeryToken] public async Task<IActionResult> Buy() => await Save(false);

    private async Task<IActionResult> Save(bool block)
    {
        if (UserId is null) return Login();
        var draft = HttpContext.Session.GetString("BookingDraft");
        if (draft is null) { TempData["Error"] = "Your booking session expired. Please search again."; return RedirectToAction("Search", "Flight"); }
        var request = System.Text.Json.JsonSerializer.Deserialize<BookingRequest>(draft);
        if (request is null) return RedirectToAction("Search", "Flight");
        // Re-validate server-side immediately before the charge so a tampered/expired draft cannot be used.
        request.SeatClassId = NormalizeSeatClass(request.SeatClassId);
        if (!IsValidIdempotencyKey(request.IdempotencyKey)) request.IdempotencyKey = NewIdempotencyKey();
        var result = await reservations.CreateAsync(UserId.Value, request, block);
        if (!result.Success || result.Booking is null)
        {
            // Keep the draft alive on failure so passenger details and the emergency contact survive a retry.
            HttpContext.Session.SetString("BookingDraft", System.Text.Json.JsonSerializer.Serialize(request));
            TempData["Error"] = result.Message;
            return RedirectToAction(nameof(TicketOptions));
        }
        HttpContext.Session.Remove("BookingDraft");
        TempData["Message"] = block ? "Your fare has been blocked. Confirm it any time before the hold expires." : "Your e-ticket has been issued. SkyMiles earned!";
        return RedirectToAction(nameof(Status), new { id = result.Booking.BookingId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Confirm(string blockingNumber)
    {
        if (UserId is null) return Login();
        var result = await reservations.ConfirmAsync(UserId.Value, blockingNumber);
        TempData[result.Success ? "Message" : "Error"] = result.Message;
        return RedirectToAction(nameof(MyBookings));
    }

    public async Task<IActionResult> MyBookings()
    {
        if (UserId is null) return Login();
        var bookings = await db.Bookings
            .Include(x => x.Flight).ThenInclude(f => f.OriginCity)
            .Include(x => x.Flight).ThenInclude(f => f.DestinationCity)
            .Include(x => x.Flight).ThenInclude(f => f.OriginAirport)
            .Include(x => x.Flight).ThenInclude(f => f.DestinationAirport)
            .Where(x => x.UserId == UserId).OrderByDescending(x => x.BookingDate).ToListAsync();
        return View(bookings);
    }

    // Booking / ticket status page. Supports deep-link by id, lookup by reference (guests allowed
    // for read-only reference lookups), or latest booking for signed-in members.
    [EnableRateLimiting("public-lookup")]
    public async Task<IActionResult> Status(int? id, string? reference)
    {
        var userId = HttpContext.Session.GetInt32("UserId");
        Booking? booking = null;
        if (!string.IsNullOrWhiteSpace(reference))
        {
            // A booking reference is not authentication. Require a signed-in owner and scope to their bookings.
            if (!userId.HasValue) return Login();
            var r = reference.Trim();
            booking = await db.Bookings
                .Include(x => x.Flight).ThenInclude(f => f.OriginCity)
                .Include(x => x.Flight).ThenInclude(f => f.DestinationCity)
                .Include(x => x.Flight).ThenInclude(f => f.OriginAirport)
                .Include(x => x.Flight).ThenInclude(f => f.DestinationAirport)
                .Include(x => x.Passengers)
                .Where(x => x.UserId == userId.Value && (x.ConfirmationNumber == r || x.BlockingNumber == r))
                .FirstOrDefaultAsync();
            if (booking is null) ModelState.AddModelError("", $"No booking found for reference '{r}'.");
        }
        else if (id.HasValue)
        {
            if (!userId.HasValue) return Login();
            booking = await db.Bookings
                .Include(x => x.Flight).ThenInclude(f => f.OriginCity)
                .Include(x => x.Flight).ThenInclude(f => f.DestinationCity)
                .Include(x => x.Flight).ThenInclude(f => f.OriginAirport)
                .Include(x => x.Flight).ThenInclude(f => f.DestinationAirport)
                .Include(x => x.Passengers)
                .Where(x => x.BookingId == id.Value && x.UserId == userId.Value)
                .FirstOrDefaultAsync();
        }
        else if (userId.HasValue)
        {
            booking = await db.Bookings
                .Include(x => x.Flight).ThenInclude(f => f.OriginCity)
                .Include(x => x.Flight).ThenInclude(f => f.DestinationCity)
                .Include(x => x.Flight).ThenInclude(f => f.OriginAirport)
                .Include(x => x.Flight).ThenInclude(f => f.DestinationAirport)
                .Include(x => x.Passengers)
                .Where(x => x.UserId == userId.Value)
                .OrderByDescending(x => x.BookingDate)
                .FirstOrDefaultAsync();
        }
        // Load the itinerary (with its normalized legs and each leg's flight and cities) for grouped journeys.
        if (booking?.ItineraryId is int itId)
        {
            var itinerary = await db.Itineraries.FirstOrDefaultAsync(i => i.ItineraryId == itId);
            if (itinerary is not null)
            {
                var legs = await db.ItineraryLegs
                    .Include(l => l.Flight).ThenInclude(f => f.OriginCity)
                    .Include(l => l.Flight).ThenInclude(f => f.DestinationCity)
                    .Where(l => l.ItineraryId == itId)
                    .OrderBy(l => l.Sequence)
                    .ToListAsync();
                foreach (var leg in legs) itinerary.Legs.Add(leg);
                booking.Itinerary = itinerary;
            }
        }
        if (booking is not null && booking.Passengers.Count > 0)
        {
            var passengerIds = booking.Passengers.Select(p => p.PassengerId).ToList();
            var seats = await db.SeatAssignments.AsNoTracking()
                .Where(s => s.FlightId == booking.FlightId && passengerIds.Contains(s.PassengerId))
                .ToListAsync();
            ViewBag.SeatByPassenger = seats.ToDictionary(s => s.PassengerId, s => s.SeatNumber);
        }
        return View(booking);
    }

    // Check-in — list active upcoming bookings and check travelers in on the day of departure.
    public async Task<IActionResult> CheckIn()
    {
        if (UserId is null) return Login();
        var bookings = await db.Bookings
            .Include(x => x.Flight).ThenInclude(f => f.OriginCity).Include(x => x.Flight).ThenInclude(f => f.DestinationCity)
            .Include(x => x.Flight).ThenInclude(f => f.OriginAirport).Include(x => x.Flight).ThenInclude(f => f.DestinationAirport)
            .Where(x => x.UserId == UserId && x.BookingStatus == BookingStatus.Active)
            .OrderBy(x => x.DepartureDate).ThenBy(x => x.CreatedAt).ToListAsync();
        return View(bookings);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CheckIn(int id)
    {
        if (UserId is null) return Login();
        var booking = await db.Bookings.Include(x => x.Flight).Include(x => x.Passengers)
            .FirstOrDefaultAsync(x => x.BookingId == id && x.UserId == UserId && x.BookingStatus == BookingStatus.Active);
        if (booking is null) { TempData["Error"] = "Active booking not found."; return RedirectToAction(nameof(CheckIn)); }
        if (booking.BookingType != BookingType.Confirmed) { TempData["Error"] = "Only confirmed e-tickets can be checked in. Confirm your fare hold first."; return RedirectToAction(nameof(CheckIn)); }
        if (booking.Flight.Departure <= DateTime.Now) { TempData["Error"] = "This flight has already departed."; return RedirectToAction(nameof(CheckIn)); }
        if (booking.IsCheckedIn) { TempData["Message"] = $"You are already checked in for SkyPulse {booking.Flight.FlightNumber}."; return RedirectToAction(nameof(CheckIn)); }
        booking.CheckedInAt = DateTime.UtcNow;
        booking.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        TempData["Message"] = $"Checked in. Welcome aboard SkyPulse {booking.Flight.FlightNumber}.";
        return RedirectToAction(nameof(Status), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id)
    {
        if (UserId is null) return Login();
        var result = await reservations.CancelAsync(UserId.Value, id);
        TempData[result.Success ? "Message" : "Error"] = $"{result.Message} Refund: {result.Refund:C}";
        return RedirectToAction(nameof(MyBookings));
    }

    // GET — reschedule options for an active booking.
    public async Task<IActionResult> Reschedule(int id)
    {
                if (UserId is null) return Login();
        var booking = await db.Bookings.Include(x => x.Flight).ThenInclude(f => f.OriginCity).Include(x => x.Flight).ThenInclude(f => f.DestinationCity)
            .FirstOrDefaultAsync(x => x.BookingId == id && x.UserId == UserId && x.BookingStatus == BookingStatus.Active);
        if (booking is null) { TempData["Error"] = "Active booking not found."; return RedirectToAction(nameof(MyBookings)); }
        // Only confirmed e-tickets may be rescheduled; a blocked fare hold must be confirmed first.
        if (booking.BookingType != BookingType.Confirmed) { TempData["Error"] = "Only confirmed tickets can be rescheduled. Please confirm your fare hold first."; return RedirectToAction(nameof(MyBookings)); }
        // Flight.Departure and Booking.PassengerCount are [NotMapped] computed properties and
        // therefore cannot appear inside a SQL query. Capture their underlying mapped column
        // values into local scalars so EF Core can translate the predicate to SQL.
        var now = DateTime.Now;
        var originCityId = booking.Flight.OriginCityId;
        var destinationCityId = booking.Flight.DestinationCityId;
        var flightId = booking.FlightId;
        var passengerCount = booking.NumberOfAdults + booking.NumberOfChildren + booking.NumberOfSeniors;
        var isBusiness = booking.SeatClassId == FareCalculator.BusinessSeatClassId;
        var alternatives = await db.Flights.Include(x => x.OriginCity).Include(x => x.DestinationCity)
            .Where(x => x.OriginCityId == originCityId && x.DestinationCityId == destinationCityId
                        && x.FlightId != flightId && x.FlightStatus == FlightStatus.Scheduled
                        // Equivalent to the unmapped (DepartureDate.Date + DepartureTime) > now.
                        && (x.DepartureDate.Date > now.Date
                            || (x.DepartureDate.Date == now.Date && x.DepartureTime > now.TimeOfDay))
                        && (isBusiness ? x.BusinessSeats : x.EconomySeats) >= passengerCount)
            .OrderBy(x => x.DepartureDate).ThenBy(x => x.DepartureTime).ToListAsync();
        var seatClassId = booking.SeatClassId == FareCalculator.BusinessSeatClassId ? FareCalculator.BusinessSeatClassId : FareCalculator.EconomySeatClassId;
        var faresByFlightId = new Dictionary<int, decimal>();
        foreach (var f in alternatives)
            faresByFlightId[f.FlightId] = await FareCalculator.GetFareAsync(db, f, seatClassId);
        var model = new RescheduleViewModel
        {
            BookingId = booking.BookingId,
            Reference = booking.ConfirmationNumber ?? booking.BlockingNumber,
            Route = $"{booking.Flight.OriginCity.CityName} → {booking.Flight.DestinationCity.CityName}",
            CurrentDeparture = booking.Flight.Departure,
            CurrentTotal = booking.TotalPrice,
            AlternativeFlights = alternatives,
            SeatClassId = seatClassId,
            PassengerCount = passengerCount,
            FaresByFlightId = faresByFlightId
        };
        // Round trip: also offer return-direction alternatives so BOTH legs move together.
        ViewBag.IsRoundTrip = false;
        if (booking.ItineraryId.HasValue)
        {
            var group = await db.Bookings.Include(x => x.Flight)
                .Where(x => x.ItineraryId == booking.ItineraryId && x.BookingStatus == BookingStatus.Active)
                .OrderBy(x => x.DepartureDate).ToListAsync();
            if (group.Count == 2)
            {
                ViewBag.IsRoundTrip = true;
                var retLeg = group[1];
                var returnAlternatives = await db.Flights.Include(x => x.OriginCity).Include(x => x.DestinationCity)
                    .Where(x => x.OriginCityId == retLeg.Flight.OriginCityId && x.DestinationCityId == retLeg.Flight.DestinationCityId
                                && x.FlightId != retLeg.FlightId && x.FlightStatus == FlightStatus.Scheduled
                                && (x.DepartureDate.Date > now.Date || (x.DepartureDate.Date == now.Date && x.DepartureTime > now.TimeOfDay))
                                && (isBusiness ? x.BusinessSeats : x.EconomySeats) >= passengerCount)
                    .OrderBy(x => x.DepartureDate).ThenBy(x => x.DepartureTime).ToListAsync();
                var returnFares = new Dictionary<int, decimal>();
                foreach (var f in returnAlternatives) returnFares[f.FlightId] = await FareCalculator.GetFareAsync(db, f, seatClassId);
                ViewBag.ReturnAlternatives = returnAlternatives;
                ViewBag.ReturnFares = returnFares;
            }
        }
        return View(model);
    }

    // POST — reschedule via the authoritative service. A grouped (round-trip) itinerary moves both
    // legs atomically; a single leg of a group is never moved alone. Connecting (>2) is rejected.
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Reschedule(int id, int newFlightId, int? returnFlightId = null, string? legFlightIds = null)
    {
        if (UserId is null) return Login();
        List<int>? legs = null;
        if (!string.IsNullOrWhiteSpace(legFlightIds))
        {
            legs = legFlightIds
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => int.TryParse(s, out var legId) ? legId : 0)
                .Where(legId => legId > 0)
                .ToList();
        }
        var result = await reservations.RescheduleAsync(UserId.Value, id, newFlightId, returnFlightId, legFlightIds: legs);
        if (!result.Success)
        {
            TempData["Error"] = result.Message;
            return RedirectToAction(nameof(Reschedule), new { id });
        }
        TempData["Message"] = $"{result.Message} New reference: {result.ConfirmationNumber}";
        return RedirectToAction(nameof(MyBookings));
    }
}


