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
    public const int MinAdvancePurchaseDays = 21;
    public const decimal AdvancePurchaseDiscountPercent = 10m;

    public static int EconomySeatClassId { get; } = 1;
    public static int BusinessSeatClassId { get; } = 2;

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

    /// <summary>Returns the distinct cities that currently have operational flights.</summary>
    public async Task<List<int>> ServicedCityIdsAsync()
    {
        var origins = await db.Flights.AsNoTracking().Select(x => x.OriginCityId).Distinct().ToListAsync();
        var destinations = await db.Flights.AsNoTracking().Select(x => x.DestinationCityId).Distinct().ToListAsync();
        return origins.Concat(destinations).Distinct().ToList();
    }

    /// <summary>Returns the nearest serviced city for a city that has no direct service.</summary>
    public async Task<City?> FindNearestServicedCityAsync(int unservicedCityId)
    {
        var city = await db.Cities.AsNoTracking().FirstOrDefaultAsync(x => x.CityId == unservicedCityId);
        if (city is null) return null;
        if (city.NearestServicedCityId is null) return city;
        return await db.Cities.AsNoTracking().FirstOrDefaultAsync(x => x.CityId == city.NearestServicedCityId);
    }

    /// <summary>Searches all operational itineraries (direct + connecting) for a city pair and date window.</summary>
    public async Task<List<FlightItinerary>> SearchAsync(int originCityId, int destinationCityId, DateTime departure, DateTime? rangeEnd, int seatClassId, int travelers, int adults, int children, int seniors, CancellationToken ct = default)
    {
        var end = rangeEnd ?? departure.AddDays(1);
        var legs = await db.Flights.AsNoTracking()
            .Where(x => x.FlightStatus == FlightStatus.Scheduled
                        && x.DepartureDate.Date >= departure.Date
                        && x.DepartureDate.Date <= end.Date)
            .ToListAsync(ct);

        var usable = legs
            .Where(x => SeatsAvailable(x, seatClassId, travelers))
            .Where(x => (x.DepartureDate.Date + x.DepartureTime) >= departure)
            .Where(x => (x.DepartureDate.Date + x.DepartureTime) <= end.AddDays(1))
            .ToList();

        var results = new List<FlightItinerary>();
        var queue = new Queue<List<Flight>>();
        foreach (var leg in usable.Where(x => x.OriginCityId == originCityId).OrderBy(x => x.DepartureDate).ThenBy(x => x.DepartureTime))
        {
            var path = new List<Flight> { leg };
            if (leg.DestinationCityId == destinationCityId) results.Add(await BuildItineraryAsync(path, seatClassId, travelers, adults, children, seniors, ct));
            else queue.Enqueue(path);
        }

        while (queue.Count > 0 && results.Count < 25)
        {
            var path = queue.Dequeue();
            var last = path[^1];
            var visited = new List<int> { path[0].OriginCityId };
            for (var i = 0; i < path.Count - 1; i++) visited.Add(path[i].DestinationCityId);
            var minConnectionDepart = last.DepartureDate.Date + last.ArrivalTime + TimeSpan.FromMinutes(MinConnectionMinutes);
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
                if (next.DestinationCityId == destinationCityId) results.Add(await BuildItineraryAsync(newPath, seatClassId, travelers, adults, children, seniors, ct));
                else queue.Enqueue(newPath);
            }
        }

        return results
            .OrderBy(x => x.TotalPrice).ThenBy(x => x.TotalDuration).ToList();
    }

    private async Task<FlightItinerary> BuildItineraryAsync(List<Flight> legs, int seatClassId, int travelers, int adults, int children, int seniors, CancellationToken ct = default)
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
                StopoverCity = i > 0 ? leg.OriginCityId.ToString() : null,
                StopoverMinutes = i > 0 ? (int)(leg.Departure - (legs[i - 1].DepartureDate.Date + legs[i - 1].ArrivalTime)).TotalMinutes : 0
            });
            pricePerTraveler += await GetFareAsync(leg, seatClassId, ct);
        }
        itinerary.PricePerTraveler = decimal.Round(pricePerTraveler, 2);
        itinerary.TotalPrice = decimal.Round(pricePerTraveler * travelers, 2);
        return itinerary;
    }

    private bool SeatsAvailable(Flight flight, int seatClassId, int travelers)
    {
        if (travelers <= 0) return true;
        return seatClassId == BusinessSeatClassId
            ? flight.BusinessSeats >= travelers
            : flight.EconomySeats >= travelers;
    }

    /// <summary>Returns the effective fare for a flight/class combination, applying the flexible pricing policy.</summary>
    public async Task<decimal> GetFareAsync(Flight flight, int seatClassId, CancellationToken ct = default)
    {
        var fare = await db.FlightFares.AsNoTracking()
            .Where(x => x.FlightSchedule.FlightId == flight.FlightId && x.SeatClassId == seatClassId)
            .OrderByDescending(x => x.FlightScheduleId)
            .FirstOrDefaultAsync(ct);
        var price = fare?.CurrentPrice > 0 ? fare.CurrentPrice : flight.TicketPrice;
        if ((flight.Departure - DateTime.UtcNow).TotalDays >= MinAdvancePurchaseDays) price = decimal.Round(price * (1m - AdvancePurchaseDiscountPercent / 100m), 2);
        return decimal.Round(price, 2);
    }

    /// <summary>Returns the cancellation rules that apply to the fare.</summary>
    public async Task<List<CancellationRule>> GetCancellationRulesAsync(CancellationToken ct = default)
        => await db.CancellationRules.OrderByDescending(x => x.MinimumDaysBeforeDeparture).ToListAsync(ct);
}
