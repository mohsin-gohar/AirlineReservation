namespace AirlineReservation.Models;

/// <summary>
/// A single normalized, persisted leg of a journey (connecting / multi-leg). Unlike the legacy
/// comma-separated <see cref="Itinerary.OnwardLegIds"/>, each leg is its own row so a journey can
/// be queried, cancelled, rescheduled and displayed leg-by-leg without string parsing.
/// </summary>
public class ItineraryLeg
{
    public int ItineraryLegId { get; set; }
    public int ItineraryId { get; set; }
    public int FlightId { get; set; }
    /// <summary>0-based travel order (0 = first leg).</summary>
    public int Sequence { get; set; }
    /// <summary>Stopover city name for this leg (null for the first leg).</summary>
    public string? StopoverCity { get; set; }
    public Itinerary Itinerary { get; set; } = null!;
    public Flight Flight { get; set; } = null!;
}

/// <summary>
/// A single flight leg of a journey. For connecting itineraries the leg may carry the
/// city where the previous flight was scheduled to arrive (the stopover).
/// </summary>
public class FlightLeg
{
    public Flight Flight { get; set; } = null!;
    public string? StopoverCity { get; set; }
    public int StopoverMinutes { get; set; }
}

/// <summary>
/// A bookable journey: one or more flight legs with connection details.
/// Direct journeys have a single leg; connecting journeys have intermediate stopovers.
/// </summary>
public class FlightItinerary
{
    public List<FlightLeg> Legs { get; set; } = new();
    public int TravelerCount { get; set; }
    public int Adults { get; set; }
    public int Children { get; set; }
    public int Seniors { get; set; }
    public int SeatClassId { get; set; }
    /// <summary>Search trip type this itinerary was returned for (context only; pairing is CF-002).</summary>
    public TripType TripType { get; set; } = TripType.OneWay;
    /// <summary>True when the itinerary came from the return half of a round-trip search.</summary>
    public bool IsReturnLeg { get; set; }

    public bool IsDirect => Legs.Count == 1;
    public int StopCount => Math.Max(0, Legs.Count - 1);

    public DateTime DepartureDateTime => Legs[0].Flight.Departure;
    public DateTime ArrivalDateTime => Legs[Legs.Count - 1].Flight.Arrival;
    public TimeSpan TotalDuration => ArrivalDateTime - DepartureDateTime;

    /// <summary>Traveler-friendly duration (e.g. "1h 40m") instead of the raw TimeSpan "01:40:00".</summary>
    public string TotalDurationDisplay
    {
        get
        {
            var hours = (int)TotalDuration.TotalHours;
            var minutes = TotalDuration.Minutes;
            if (hours <= 0) return $"{minutes}m";
            return minutes == 0 ? $"{hours}h" : $"{hours}h {minutes:00}m";
        }
    }

    /// <summary>Price of a single traveler's ticket for the requested cabin.</summary>
    public decimal PricePerTraveler { get; set; }

    /// <summary>Total price for the whole travel party (sum of per-traveler fares).</summary>
    public decimal TotalPrice { get; set; }
}

/// <summary>
/// Page-level flight search result: onward and (for round trips) return itineraries,
/// plus the cancellation rules that apply to the fare.
/// </summary>
public class FlightSearchResultsViewModel
{
    public int OriginCityId { get; set; }
    public int DestinationCityId { get; set; }
    public string? OriginCity { get; set; }
    public string? DestinationCity { get; set; }
    public DateTime DepartureDate { get; set; }
    public DateTime? ReturnDate { get; set; }
    public TripType TripType { get; set; }
    public int Adults { get; set; } = 1;
    public int Children { get; set; }
    public int Seniors { get; set; }
    public int SeatClassId { get; set; }
    public List<FlightItinerary> Flights { get; set; } = new();
    public List<FlightItinerary> ReturnFlights { get; set; } = new();
    public List<CancellationRule> CancellationRules { get; set; } = new();
}
