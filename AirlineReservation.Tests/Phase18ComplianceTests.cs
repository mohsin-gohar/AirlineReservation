using AirlineReservation.Controllers;
using AirlineReservation.Data;
using AirlineReservation.Models;
using AirlineReservation.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace AirlineReservation.Tests;

/// <summary>
/// Phase 18 compliance tests: homepage ID-based search resolution, atomic round-trip rescheduling
/// (both legs, fare difference, inventory), connecting reschedule rejection, and ledger-based revenue.
/// </summary>
public class Phase18ComplianceTests
{
    private static ApplicationDbContext CreateDb(params object[] seed)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        var db = new ApplicationDbContext(options);
        db.AddRange(seed);
        db.SaveChanges();
        return db;
    }

    private static ReservationService CreateService(ApplicationDbContext db)
        => TestServices.Reservation(db);

    private static User User() => new()
    {
        UserId = 1, Email = "test@example.com", Password = "TestPass123!", FirstName = "Test", LastName = "User", SkyMiles = 0
    };

    private static Flight Flight(int id, int origin, int dest, DateTime date, TimeSpan dep, TimeSpan arr, decimal price, int eco = 100, int biz = 10) => new()
    {
        FlightId = id, FlightNumber = $"AR{id:000}", OriginCityId = origin, DestinationCityId = dest,
        DepartureDate = date, DepartureTime = dep, ArrivalTime = arr, Duration = "2h 0m",
        EconomySeats = eco, BusinessSeats = biz, TicketPrice = price, FlightStatus = FlightStatus.Scheduled
    };

    // ---- A. Homepage search (ID-based) resolves without requiring OriginText ----

    [Fact]
    public async Task HomepageSearch_ById_ResolvesAndReturnsResults()
    {
        var day = DateTime.Today.AddDays(20);
        await using var db = CreateDb(
            new City { CityId = 1, CityName = "New York" },
            new City { CityId = 2, CityName = "Los Angeles" },
            Flight(1, 1, 2, day, new TimeSpan(8, 0, 0), new TimeSpan(11, 0, 0), 300m));
        var controller = new FlightController(db, new FlightSearchService(db));
        controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
        // Homepage posts OriginCityId / DestinationCityId with NO OriginText / DestinationText.
        var model = new FlightSearchViewModel
        {
            OriginCityId = 1, DestinationCityId = 2, DepartureDate = day,
            Adults = 1, SeatClassId = 1, TripType = TripType.OneWay
        };

        var result = await controller.Results(model);

        var view = Assert.IsType<ViewResult>(result);
        Assert.NotEqual("Search", view.ViewName); // "Search" would mean the required-text validation failed
    }

    [Fact]
    public async Task HomepageSearch_AmbiguousText_ReturnsSuggestions()
    {
        var day = DateTime.Today.AddDays(20);
        await using var db = CreateDb(
            new City { CityId = 1, CityName = "Springfield", StateOrRegion = "Illinois" },
            new City { CityId = 2, CityName = "Springfield", StateOrRegion = "Massachusetts" },
            new City { CityId = 3, CityName = "Los Angeles" },
            Flight(1, 1, 3, day, new TimeSpan(8, 0, 0), new TimeSpan(11, 0, 0), 300m));
        var controller = new FlightController(db, new FlightSearchService(db));
        controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
        var model = new FlightSearchViewModel
        {
            OriginText = "Springfield", DestinationCityId = 3, DepartureDate = day,
            Adults = 1, SeatClassId = 1, TripType = TripType.OneWay
        };

        var result = await controller.Results(model);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("Search", view.ViewName);
        Assert.NotNull(view.ViewData["OriginSuggestions"]);
    }

    // ---- C. Round-trip rescheduling moves BOTH legs atomically ----

    [Fact]
    public async Task RoundTrip_Reschedule_MovesBothLegsAtomically_WithInventoryAndFareDifference()
    {
        var onward = DateTime.Today.AddDays(30);
        var back = onward.AddDays(7);
        var newOnward = onward.AddDays(1);
        var newBack = back.AddDays(1);
        await using var db = CreateDb(User(),
            Flight(1, 1, 2, onward, new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0), 200m),
            Flight(2, 2, 1, back, new TimeSpan(16, 0, 0), new TimeSpan(18, 0, 0), 250m),
            Flight(3, 1, 2, newOnward, new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0), 220m),
            Flight(4, 2, 1, newBack, new TimeSpan(16, 0, 0), new TimeSpan(18, 0, 0), 260m),
            new CancellationRule { CancellationRuleId = 1, MinimumDaysBeforeDeparture = 0, RefundPercentage = 100 });
        var service = CreateService(db);
        var request = new BookingRequest
        {
            FlightId = 1, ReturnFlightId = 2, NumberOfAdults = 1, SeatClassId = 1, TripType = TripType.RoundTrip,
            IdempotencyKey = Guid.NewGuid().ToString("N"),
            Passengers = { new PassengerInput { FirstName = "Ada", LastName = "Lovelace" } }
        };
        var created = await service.CreateAsync(1, request, block: false);
        Assert.True(created.Success);
        var primaryId = created.Booking!.BookingId;

        var result = await service.RescheduleAsync(1, primaryId, newFlightId: 3, returnFlightId: 4);

        Assert.True(result.Success);
        // Both legs moved to the new flights.
        var onwardBooking = await db.Bookings.SingleAsync(x => x.FlightId == 3);
        var returnBooking = await db.Bookings.SingleAsync(x => x.FlightId == 4);
        Assert.NotNull(onwardBooking.ConfirmationNumber);
        // Old flights restored, new flights decremented.
        Assert.Equal(100, (await db.Flights.SingleAsync(x => x.FlightId == 1)).EconomySeats);
        Assert.Equal(100, (await db.Flights.SingleAsync(x => x.FlightId == 2)).EconomySeats);
        Assert.Equal(99, (await db.Flights.SingleAsync(x => x.FlightId == 3)).EconomySeats);
        Assert.Equal(99, (await db.Flights.SingleAsync(x => x.FlightId == 4)).EconomySeats);
        // Combined new charge = (220 + 260) * 0.9 = 432; original charge 405 + 27 adjustment = 432 total.
        var charges = await db.Payments.Where(x => x.TransactionType == PaymentTransactionType.Charge).SumAsync(x => x.Amount);
        Assert.Equal(432m, charges); // original 405 + 27 adjustment
    }

    [Fact]
    public async Task RoundTrip_Reschedule_Rejected_WhenReturnFlightMissing()
    {
        var onward = DateTime.Today.AddDays(30);
        var back = onward.AddDays(7);
        await using var db = CreateDb(User(),
            Flight(1, 1, 2, onward, new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0), 200m),
            Flight(2, 2, 1, back, new TimeSpan(16, 0, 0), new TimeSpan(18, 0, 0), 250m),
            Flight(3, 1, 2, onward.AddDays(1), new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0), 220m));
        var service = CreateService(db);
        var created = await service.CreateAsync(1, new BookingRequest
        {
            FlightId = 1, ReturnFlightId = 2, NumberOfAdults = 1, SeatClassId = 1, TripType = TripType.RoundTrip,
            IdempotencyKey = Guid.NewGuid().ToString("N"),
            Passengers = { new PassengerInput { FirstName = "Ada", LastName = "Lovelace" } }
        }, block: false);
        Assert.True(created.Success);

        var result = await service.RescheduleAsync(1, created.Booking!.BookingId, newFlightId: 3, returnFlightId: null);

        Assert.False(result.Success);
        // Original legs untouched.
        Assert.Equal(99, (await db.Flights.SingleAsync(x => x.FlightId == 1)).EconomySeats);
        Assert.Equal(99, (await db.Flights.SingleAsync(x => x.FlightId == 2)).EconomySeats);
    }

    [Fact]
    public async Task Connecting_Reschedule_MovesAllLegsAtomically()
    {
        var day = DateTime.Today.AddDays(30);
        await using var db = CreateDb(User(),
            Flight(1, 1, 2, day, new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0), 200m),
            Flight(2, 2, 3, day, new TimeSpan(14, 0, 0), new TimeSpan(17, 0, 0), 250m),
            Flight(3, 1, 2, day.AddDays(1), new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0), 220m),
            Flight(4, 2, 3, day.AddDays(1), new TimeSpan(14, 0, 0), new TimeSpan(17, 0, 0), 260m));
        var service = CreateService(db);
        var created = await service.CreateAsync(1, new BookingRequest
        {
            FlightId = 1, LegFlightIds = { 1, 2 }, NumberOfAdults = 1, SeatClassId = 1, TripType = TripType.OneWay,
            IdempotencyKey = Guid.NewGuid().ToString("N"),
            Passengers = { new PassengerInput { FirstName = "Ada", LastName = "Lovelace" } }
        }, block: false);
        Assert.True(created.Success);
        var primaryId = created.Booking!.BookingId;

        var result = await service.RescheduleAsync(1, primaryId, newFlightId: 3, returnFlightId: null, legFlightIds: new List<int> { 3, 4 });

        Assert.True(result.Success);
        var itineraryId = (await db.Bookings.FindAsync(primaryId))!.ItineraryId!.Value;
        var legFlights = await db.ItineraryLegs.Where(l => l.ItineraryId == itineraryId).OrderBy(l => l.Sequence).Select(l => l.FlightId).ToListAsync();
        Assert.Equal(new List<int> { 3, 4 }, legFlights);
        var moved = await db.Bookings.Where(b => b.ItineraryId == itineraryId).OrderBy(b => b.DepartureDate).Select(b => b.FlightId).ToListAsync();
        Assert.Equal(new List<int> { 3, 4 }, moved);
        // Inventory: old legs restored, new legs reserved.
        Assert.Equal(100, (await db.Flights.FindAsync(1))!.EconomySeats);
        Assert.Equal(100, (await db.Flights.FindAsync(2))!.EconomySeats);
        Assert.Equal(99, (await db.Flights.FindAsync(3))!.EconomySeats);
        Assert.Equal(99, (await db.Flights.FindAsync(4))!.EconomySeats);
        // Concrete seats moved with inventory.
        Assert.Equal(0, await db.SeatAssignments.CountAsync(s => s.FlightId == 1 || s.FlightId == 2));
        Assert.Equal(1, await db.SeatAssignments.CountAsync(s => s.FlightId == 3));
        Assert.Equal(1, await db.SeatAssignments.CountAsync(s => s.FlightId == 4));
    }

    // ---- D. Revenue is derived from the completed payment ledger ----

    [Fact]
    public async Task Revenue_FromLedger_NotInflatedByPerLegBookingTotals()
    {
        var onward = DateTime.Today.AddDays(30);
        var back = onward.AddDays(7);
        await using var db = CreateDb(User(),
            Flight(1, 1, 2, onward, new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0), 200m),
            Flight(2, 2, 1, back, new TimeSpan(16, 0, 0), new TimeSpan(18, 0, 0), 250m),
            new CancellationRule { CancellationRuleId = 1, MinimumDaysBeforeDeparture = 14, RefundPercentage = 50 });
        var service = CreateService(db);
        var created = await service.CreateAsync(1, new BookingRequest
        {
            FlightId = 1, ReturnFlightId = 2, NumberOfAdults = 1, SeatClassId = 1, TripType = TripType.RoundTrip,
            IdempotencyKey = Guid.NewGuid().ToString("N"),
            Passengers = { new PassengerInput { FirstName = "Ada", LastName = "Lovelace" } }
        }, block: false);
        Assert.True(created.Success);
        await service.CancelAsync(1, created.Booking!.BookingId);

        // Ledger: one completed charge of 405 ((200+250)*0.9), one completed refund of 50% = 202.5.
        var grossCharges = await db.Payments.Where(x => x.TransactionType == PaymentTransactionType.Charge && x.Status == PaymentStatus.Completed).SumAsync(x => x.Amount);
        var refunds = await db.Payments.Where(x => x.TransactionType == PaymentTransactionType.Refund && x.Status == PaymentStatus.Completed).SumAsync(x => x.Amount);

        Assert.Equal(405m, grossCharges);
        Assert.Equal(202.5m, refunds);
        Assert.Equal(202.5m, grossCharges - refunds); // net revenue
        // The naive per-leg sum would be 405 (primary) + 225 (return) = 630 — NOT used.
        var naivePerLegSum = await db.Bookings.Where(x => x.BookingStatus == BookingStatus.Cancelled).SumAsync(x => x.TotalPrice);
        Assert.Equal(630m, naivePerLegSum);
        Assert.NotEqual(naivePerLegSum, grossCharges);
    }
}