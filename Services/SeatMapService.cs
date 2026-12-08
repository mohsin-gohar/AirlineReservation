using AirlineReservation.Data;
using AirlineReservation.Models;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Services;

/// <summary>One seat cell in the interactive seat map.</summary>
public sealed record SeatInfo(string SeatNumber, bool IsOccupied, int SeatClassId);

/// <summary>
/// Deterministic, database-backed seat layout. Availability is derived from persisted
/// <see cref="SeatAssignment"/> rows; the unique (FlightId, SeatNumber) index is the durable
/// guard against double allocation under concurrency.
/// </summary>
public class SeatMapService(ApplicationDbContext db)
{
    public const int EconomySeatClassId = FareCalculator.EconomySeatClassId;
    public const int BusinessSeatClassId = FareCalculator.BusinessSeatClassId;
    private const string BusinessColumns = "ABCD";
    private const string EconomyColumns = "ABCDEF";
    private const int EconomyFirstRow = 10;

    /// <summary>Full physical layout for a flight/cabin, independent of occupancy.</summary>
    public static IReadOnlyList<string> LayoutFor(Flight flight, int seatClassId)
    {
        var seats = new List<string>();
        if (seatClassId == BusinessSeatClassId)
        {
            var rows = Math.Max(0, (int)Math.Ceiling(flight.BusinessSeats / (double)BusinessColumns.Length));
            for (var row = 1; row <= rows; row++)
                foreach (var col in BusinessColumns) seats.Add($"{row}{col}");
        }
        else
        {
            var rows = Math.Max(0, (int)Math.Ceiling(flight.EconomySeats / (double)EconomyColumns.Length));
            for (var row = EconomyFirstRow; row < EconomyFirstRow + rows; row++)
                foreach (var col in EconomyColumns) seats.Add($"{row}{col}");
        }
        return seats;
    }

    /// <summary>
    /// Resolves a seat for every passenger. Explicit choices are validated (in-cabin, not taken,
    /// not duplicated); blank entries and travellers without a choice are auto-allocated from the
    /// remaining available seats. This supports the UI "pick some / auto-assign the rest" flow.
    /// </summary>
    private static (bool Success, string Message, List<string> Seats) ResolveSeats(
        IReadOnlyList<string> layout, HashSet<string> occupied, int passengerCount, IReadOnlyList<string>? requested)
    {
        if (passengerCount <= 0) return (false, "At least one passenger is required.", new List<string>());
        var seats = new string?[passengerCount];
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (requested is { Count: > 0 })
        {
            if (requested.Count > passengerCount)
                return (false, "Select at most one seat per passenger.", new List<string>());
            for (var i = 0; i < requested.Count; i++)
            {
                var raw = requested[i];
                if (string.IsNullOrWhiteSpace(raw)) continue;
                var seat = raw.Trim().ToUpperInvariant();
                if (!layout.Contains(seat, StringComparer.OrdinalIgnoreCase))
                    return (false, $"Seat {seat} is not in the selected cabin.", new List<string>());
                if (occupied.Contains(seat))
                    return (false, $"Seat {seat} is already taken. Please choose another seat.", new List<string>());
                if (!used.Add(seat))
                    return (false, "Each passenger must have a different seat.", new List<string>());
                seats[i] = seat;
            }
        }

        var remaining = layout.Where(s => !occupied.Contains(s) && !used.Contains(s)).ToList();
        for (var i = 0; i < passengerCount; i++)
        {
            if (seats[i] is not null) continue;
            if (remaining.Count == 0)
                return (false, "There are not enough available seats in this cabin.", new List<string>());
            seats[i] = remaining[0];
            remaining.RemoveAt(0);
        }
        return (true, string.Empty, seats.Select(s => s!).ToList());
    }

    /// <summary>
    /// Cheap pre-payment check so an invalid/taken seat is rejected BEFORE the customer is charged.
    /// The authoritative check still happens in <see cref="BuildAssignmentsAsync"/> inside the
    /// transaction, but this keeps the common failure path from ever reaching the provider.
    /// </summary>
    public async Task<(bool Success, string Message)> ValidateAvailabilityAsync(
        Flight flight, int seatClassId, int passengerCount, IReadOnlyList<string>? requested, CancellationToken ct = default)
    {
        if (passengerCount <= 0) return (false, "At least one passenger is required.");
        var occupied = (await db.SeatAssignments.AsNoTracking()
            .Where(x => x.FlightId == flight.FlightId)
            .Select(x => x.SeatNumber)
            .ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var resolved = ResolveSeats(LayoutFor(flight, seatClassId), occupied, passengerCount, requested);
        return (resolved.Success, resolved.Message);
    }

    public async Task<List<SeatInfo>> GetMapAsync(int flightId, int seatClassId, CancellationToken ct = default)
    {
        var flight = await db.Flights.AsNoTracking().FirstOrDefaultAsync(x => x.FlightId == flightId, ct);
        if (flight is null) return new List<SeatInfo>();
        var occupied = (await db.SeatAssignments.AsNoTracking()
            .Where(x => x.FlightId == flightId)
            .Select(x => x.SeatNumber)
            .ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return LayoutFor(flight, seatClassId)
            .Select(seat => new SeatInfo(seat, occupied.Contains(seat), seatClassId))
            .ToList();
    }

    /// <summary>
    /// Validates the requested seats (or auto-picks the first available) for every passenger on
    /// the booking. Returns unsaved assignments; the caller commits them with the booking so the
    /// seat holds and the booking are atomic.
    /// </summary>
    public async Task<(bool Success, string Message, List<SeatAssignment> Assignments)> BuildAssignmentsAsync(
        Booking booking, Flight flight, int seatClassId, IReadOnlyList<string>? requested, CancellationToken ct = default,
        IReadOnlyList<Passenger>? passengers = null, IReadOnlyList<int>? ignorePassengerIds = null)
    {
        var passengerList = passengers ?? booking.Passengers.ToList();
        if (passengerList.Count == 0) return (true, string.Empty, new List<SeatAssignment>());

        var occupiedQuery = db.SeatAssignments.AsNoTracking().Where(x => x.FlightId == flight.FlightId);
        if (ignorePassengerIds is { Count: > 0 })
        {
            var ignore = ignorePassengerIds.Distinct().ToList();
            occupiedQuery = occupiedQuery.Where(x => !ignore.Contains(x.PassengerId));
        }
        var occupied = (await occupiedQuery
            .Select(x => x.SeatNumber)
            .ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var resolved = ResolveSeats(LayoutFor(flight, seatClassId), occupied, passengerList.Count, requested);
        if (!resolved.Success) return (false, resolved.Message, new List<SeatAssignment>());
        var chosen = resolved.Seats;

        var assignments = new List<SeatAssignment>();
        for (var i = 0; i < passengerList.Count; i++)
        {
            assignments.Add(new SeatAssignment
            {
                FlightId = flight.FlightId,
                Flight = flight,
                Passenger = passengerList[i],
                SeatClassId = seatClassId,
                SeatNumber = chosen[i]
            });
        }
        return (true, string.Empty, assignments);
    }

    /// <summary>Removes every seat held by a booking's passengers (used by cancellation).</summary>
    public async Task ReleaseForBookingAsync(int bookingId, CancellationToken ct = default)
    {
        var passengerIds = await db.Passengers.Where(x => x.BookingId == bookingId)
            .Select(x => x.PassengerId).ToListAsync(ct);
        if (passengerIds.Count == 0) return;
        var seats = await db.SeatAssignments.Where(x => passengerIds.Contains(x.PassengerId)).ToListAsync(ct);
        if (seats.Count > 0) db.SeatAssignments.RemoveRange(seats);
    }

    /// <summary>Auto-allocates seats for a booking's already-persisted passengers.</summary>
    public async Task<(bool Success, string Message, List<SeatAssignment> Assignments)> BuildForExistingPassengersAsync(
        Booking booking, Flight flight, int seatClassId, CancellationToken ct = default)
    {
        var passengers = await db.Passengers.Where(x => x.BookingId == booking.BookingId).ToListAsync(ct);
        return await BuildAssignmentsAsync(booking, flight, seatClassId, null, ct, passengers);
    }
}
