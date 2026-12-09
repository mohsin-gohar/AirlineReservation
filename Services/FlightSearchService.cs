using AirlineReservation.Data;
using AirlineReservation.Models;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Services;

/// <summary>
/// Flight availability, city resolution and route (connection) search.
/// Implements the assignment Section 3.3 "Checking Availability" workflow:
/// text based city entry -> ambiguity handling -> nearest serviced city ->
/// direct service / route selection -> multi leg itinerary -> class / trip /
/// date / passenger input -> schedule + inventory query -> tabular results ->
/// round trip onward/return tables -> price + cancellation rules.
/// </summary>
public class FlightSearchService(ApplicationDbContext db)
{
    /// <summary>Minimum connection time (minutes) required between two legs.</summary>
    public const int MinConnectionMinutes = 60;

    /// <summary>Maximum number of legs allowed in a single itinerary.</summary>
    public const int MaxJourneyLegs = 4;

    /// <summary>Airline policy horizon: departure dates beyond this are not offered.</summary>
    public const int MaxSearchHorizonDays = 90;

    /// <summary>Flexible pricing policy: discount applied when the ticket is bought early enough.</summary>
    public const int MinAdvancePurchaseDays = FareCalculator.MinAdvancePurchaseDays;
    public const decimal AdvancePurchaseDiscountPercent = FareCalculator.AdvancePurchaseDiscountPercent;

    public static int EconomySeatClassId { get; } = FareCalculator.EconomySeatClassId;
    public static int BusinessSeatClassId { get; } = FareCalculator.BusinessSeatClassId;

    /// <summary>Returns the cities whose names match the entered text (contains based).</summary>
    public async Task<List<City>> ResolveCitiesAsync(string term, int take = 12)
    {
        var q = (term ?? string.Empty).Trim();
        if (q.Length < 2) return new List<City>();
        return await db.Cities
            .Where(x => x.CityName.Contains(q))
            .OrderBy(x => x.CityName)
            .Take(take)
            .ToListAsync();
    }

    /// <summary>Returns the distinct cities that currently have operational (scheduled, future) flights.</summary>
    public async Task<List<int>> ServicedCityIdsAsync()
    {
        // "Serviced" means an operational scheduled flight on or after today — a city whose only
        // flights are cancelled/completed or already in the past is NOT serviced.
        var today = DateTime.Today;
        var operational = db.Flights.AsNoTracking()
            .Where(x => x.FlightStatus == FlightStatus.Scheduled && x.DepartureDate.Date >= today);
        var origins = await operational.Select(x => x.OriginCityId).Distinct().ToListAsync();
        var destinations = await operational.Select(x => x.DestinationCityId).Distinct().ToListAsync();
        return origins.Concat(destinations).Distinct().ToList();
    }

    /// <summary>Returns the nearest serviced city for a city that has no direct service.</summary>
    public async Task<City?> FindNearestServicedCityAsync(int unservicedCityId)
    {
        var city = await db.Cities.AsNoTracking().FirstOrDefaultAsync(x => x.CityId == unservicedCityId);
        if (city is null) return null;
        // `city` itself carries NearestServicedCityId + DistanceToNearestServicedCity for the fallback message.
        if (city.NearestServicedCityId is null) return city;
        var nearest = await db.Cities.AsNoTracking().FirstOrDefaultAsync(x => x.CityId == city.NearestServicedCityId);
        if (nearest is null) return city;
        // Preserve the configured distance from the original city, not from `nearest`.
        nearest.DistanceToNearestServicedCity = city.DistanceToNearestServicedCity;
        nearest.NearestServicedCityId = city.CityId;
        return nearest;
    }

    /// <summary>Searches all operational itineraries (direct + connecting) for a city pair and date window.</summary>
    public async Task<List<FlightItinerary>> SearchAsync(int originCityId, int destinationCityId, DateTime departure, DateTime? rangeEnd, int seatClassId, int travelers, int adults, int children, int seniors, CancellationToken ct = default)
    {
        // Single-date search (no range) must be bounded to the departure DAY only — previously the
        // window was widened to departure+1 and the time filter to end+1, which leaked next-day
        // flights into a single-date result. The range end is INCLUSIVE of its whole day.
        var startDay = departure.Date;
        var endDay = (rangeEnd ?? departure).Date;
        var upperExclusive = endDay.AddDays(1); // exclusive upper bound covering the whole end day

        var legs = await db.Flights.AsNoTracking()
            .Where(x => x.FlightStatus == FlightStatus.Scheduled
                        && x.DepartureDate.Date >= startDay
                        && x.DepartureDate.Date <= endDay)
            .ToListAsync(ct);
        // Resolve cities and airports once (avoids per-leg Include and keeps the query provider-agnostic
        // across SQL Server and the in-memory test provider). The resolved entities are attached to each
        // leg so result cards can render the real airport code/city label instead of a blank line.
        var citiesById = await db.Cities.AsNoTracking().ToDictionaryAsync(x => x.CityId, ct);
        var airportsById = await db.Airports.AsNoTracking().ToDictionaryAsync(x => x.AirportId, ct);
        var cityNames = citiesById.ToDictionary(x => x.Key, x => x.Value.CityName);
        foreach (var leg in legs)
        {
            if (citiesById.TryGetValue(leg.OriginCityId, out var originCity)) leg.OriginCity = originCity;
            if (citiesById.TryGetValue(leg.DestinationCityId, out var destinationCity)) leg.DestinationCity = destinationCity;
            if (leg.OriginAirportId is int originAirportId && airportsById.TryGetValue(originAirportId, out var originAirport)) leg.OriginAirport = originAirport;
            if (leg.DestinationAirportId is int destinationAirportId && airportsById.TryGetValue(destinationAirportId, out var destinationAirport)) leg.DestinationAirport = destinationAirport;
        }

        var usable = legs
            .Where(x => SeatsAvailable(x, seatClassId, travelers))
            .Where(x => (x.DepartureDate.Date + x.DepartureTime) >= departure)
            .Where(x => (x.DepartureDate.Date + x.DepartureTime) < upperExclusive)
            .ToList();

        var results = new List<FlightItinerary>();
        var queue = new Queue<List<Flight>>();
        foreach (var leg in usable.Where(x => x.OriginCityId == originCityId).OrderBy(x => x.DepartureDate).ThenBy(x => x.DepartureTime))
        {
            var path = new List<Flight> { leg };
            if (leg.DestinationCityId == destinationCityId) results.Add(await BuildItineraryAsync(path, cityNames, seatClassId, travelers, adults, children, seniors, ct));
            else queue.Enqueue(path);
        }

        while (queue.Count > 0 && results.Count < 25)
        {
            var path = queue.Dequeue();
            var last = path[^1];
            var visited = new List<int> { path[0].OriginCityId };
            for (var i = 0; i < path.Count - 1; i++) visited.Add(path[i].DestinationCityId);
            var minConnectionDepart = last.Arrival + TimeSpan.FromMinutes(MinConnectionMinutes);
            foreach (var next in usable
                .Where(x => x.OriginCityId == last.DestinationCityId)
                .Where(x => x.FlightId != last.FlightId)
                .Where(x => (x.DepartureDate.Date + x.DepartureTime) >= minConnectionDepart)
                .Where(x => !visited.Contains(x.OriginCityId))
                .Where(x => !visited.Contains(x.DestinationCityId))
                .OrderBy(x => x.DepartureDate).ThenBy(x => x.DepartureTime))
            {
                if (path.Count >= MaxJourneyLegs) continue;
                var newPath = new List<Flight>(path) { next };
                if (next.DestinationCityId == destinationCityId) results.Add(await BuildItineraryAsync(newPath, cityNames, seatClassId, travelers, adults, children, seniors, ct));
                else queue.Enqueue(newPath);
            }
        }

        return results
            .OrderBy(x => x.TotalPrice).ThenBy(x => x.TotalDuration).ToList();
    }

    private async Task<FlightItinerary> BuildItineraryAsync(List<Flight> legs, Dictionary<int, string> cityNames, int seatClassId, int travelers, int adults, int children, int seniors, CancellationToken ct = default)
    {
        var itinerary = new FlightItinerary
        {
            Legs = new List<FlightLeg>(),
            TravelerCount = travelers,
            Adults = adults,
            Children = children,
            Seniors = seniors,
            SeatClassId = seatClassId
        };
        var pricePerTraveler = 0m;
        for (var i = 0; i < legs.Count; i++)
        {
            var leg = legs[i];
            itinerary.Legs.Add(new FlightLeg
            {
                Flight = leg,
                // Show the real stopover city NAME (not the numeric id) for connecting legs.
                StopoverCity = i > 0 ? (cityNames.TryGetValue(leg.OriginCityId, out var name) ? name : leg.OriginCityId.ToString()) : null,
                StopoverMinutes = i > 0 ? (int)(leg.Departure - legs[i - 1].Arrival).TotalMinutes : 0
            });
            pricePerTraveler += await GetFareAsync(leg, seatClassId, ct);
        }
        itinerary.PricePerTraveler = decimal.Round(pricePerTraveler, 2);
        itinerary.TotalPrice = decimal.Round(pricePerTraveler * travelers, 2);
        return itinerary;
    }

    private static bool SeatsAvailable(Flight flight, int seatClassId, int travelers) =>
        FareCalculator.SeatsAvailable(flight, seatClassId, travelers);

    /// <summary>Returns the effective fare for a flight/class combination, applying the flexible pricing policy.</summary>
    public Task<decimal> GetFareAsync(Flight flight, int seatClassId, CancellationToken ct = default) =>
        FareCalculator.GetFareAsync(db, flight, seatClassId, ct);

    /// <summary>Returns the cancellation rules that apply to the fare.</summary>
    public async Task<List<CancellationRule>> GetCancellationRulesAsync(CancellationToken ct = default)
        => await db.CancellationRules.OrderByDescending(x => x.MinimumDaysBeforeDeparture).ToListAsync(ct);
}
