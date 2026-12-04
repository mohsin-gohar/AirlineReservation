#pragma warning disable CS1998, xUnit1031
using AirlineReservation.Areas.Admin;
using AirlineReservation.Areas.Admin.Controllers;
using AirlineReservation.Controllers;
using AirlineReservation.Data;
using AirlineReservation.Models;
using AirlineReservation.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace AirlineReservation.Tests;

public class Phase21RemediationTests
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
        => new(db, new SandboxPaymentGateway(NullLogger<SandboxPaymentGateway>.Instance));

    private static User User() => new()
    {
        UserId = 1, Email = "test@example.com", Password = "TestPass123!", FirstName = "Test", LastName = "User", SkyMiles = 1000
    };

    private static City City(int id, string name) => new() { CityId = id, CityName = name };

    private static Flight Flight(int id, string number, int origin, int destination, DateTime date, TimeSpan dep, TimeSpan arr, decimal price = 500m) => new()
    {
        FlightId = id, FlightNumber = number, OriginCityId = origin, DestinationCityId = destination,
        DepartureDate = date, DepartureTime = dep, ArrivalTime = arr, Duration = "2h 00m",
        EconomySeats = 100, BusinessSeats = 10, TicketPrice = price
    };

    private static BookingRequest RoundTripRequest(int onwardId, int returnId) => new()
    {
        FlightId = onwardId,
        ReturnFlightId = returnId,
        NumberOfAdults = 1,
        SeatClassId = 1,
        TripType = TripType.RoundTrip,
        IdempotencyKey = Guid.NewGuid().ToString("N"),
        Passengers = { new PassengerInput { FirstName = "Ada", LastName = "Lovelace" } }
    };

    // D — overnight arrival crosses midnight; same-day arrival stays on the same day.
    [Fact]
    public void Flight_Arrival_CrossesMidnight_And_SameDay()
    {
        var overnight = new Flight { DepartureDate = new DateTime(2026, 6, 1), DepartureTime = new TimeSpan(23, 30, 0), ArrivalTime = new TimeSpan(2, 0, 0) };
        var sameDay = new Flight { DepartureDate = new DateTime(2026, 6, 1), DepartureTime = new TimeSpan(10, 0, 0), ArrivalTime = new TimeSpan(12, 0, 0) };

        Assert.Equal(new DateTime(2026, 6, 2, 2, 0, 0), overnight.Arrival);
        Assert.Equal(new DateTime(2026, 6, 1, 12, 0, 0), sameDay.Arrival);
    }

    // B — a return flight that does not swap origin/destination is rejected.
    [Fact]
    public async Task CreateAsync_RoundTrip_WrongDirection_Rejected()
    {
        var day = DateTime.Today.AddDays(30);
        var onward = Flight(1, "AR001", 1, 2, day, new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0));
        var wrongReturn = Flight(2, "AR002", 1, 2, day.AddDays(7), new TimeSpan(16, 0, 0), new TimeSpan(18, 0, 0)); // same direction
        await using var db = CreateDb(User(), City(1, "A"), City(2, "B"), onward, wrongReturn);
        var service = CreateService(db);

        var result = await service.CreateAsync(1, RoundTripRequest(1, 2), block: false);

        Assert.False(result.Success);
        Assert.Contains("return flight", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    // B — the return flight must differ from the onward flight.
    [Fact]
    public async Task CreateAsync_RoundTrip_SameFlight_Rejected()
    {
        var day = DateTime.Today.AddDays(30);
        var onward = Flight(1, "AR001", 1, 2, day, new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0));
        await using var db = CreateDb(User(), City(1, "A"), City(2, "B"), onward);
        var service = CreateService(db);

        var result = await service.CreateAsync(1, RoundTripRequest(1, 1), block: false);

        Assert.False(result.Success);
        Assert.Contains("must differ", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    // C — rescheduling a round trip updates the normalized ItineraryLeg rows and leg-id strings.
    [Fact]
    public async Task RescheduleRoundTrip_UpdatesItineraryLegs()
    {
        var day = DateTime.Today.AddDays(30);
        var onward = Flight(1, "AR001", 1, 2, day, new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0));
        var ret = Flight(2, "AR002", 2, 1, day.AddDays(7), new TimeSpan(16, 0, 0), new TimeSpan(18, 0, 0));
        var newOnward = Flight(3, "AR003", 1, 2, day.AddDays(1), new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0));
        var newRet = Flight(4, "AR004", 2, 1, day.AddDays(8), new TimeSpan(16, 0, 0), new TimeSpan(18, 0, 0));
        await using var db = CreateDb(User(), City(1, "A"), City(2, "B"), onward, ret, newOnward, newRet);
        var service = CreateService(db);

        var create = await service.CreateAsync(1, RoundTripRequest(1, 2), block: false);
        Assert.True(create.Success);
        var primaryId = create.Booking!.BookingId;

        var reschedule = await service.RescheduleAsync(1, primaryId, 3, 4);

        Assert.True(reschedule.Success);
        var itinerary = await db.Itineraries.Include(i => i.Legs).SingleAsync();
        Assert.Equal("3", itinerary.OnwardLegIds);
        Assert.Equal("4", itinerary.ReturnLegIds);
        Assert.Equal(new[] { 3, 4 }, itinerary.Legs.OrderBy(l => l.Sequence).Select(l => l.FlightId));
    }

    // G — an admin cancellation of a round trip cancels the whole group and restores every leg's seats.
    [Fact]
    public async Task OverrideStatus_ActiveToCancelled_CancelsWholeGroup()
    {
        var day = DateTime.Today.AddDays(30);
        var onward = Flight(1, "AR001", 1, 2, day, new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0));
        var ret = Flight(2, "AR002", 2, 1, day.AddDays(7), new TimeSpan(16, 0, 0), new TimeSpan(18, 0, 0));
        await using var db = CreateDb(User(), City(1, "A"), City(2, "B"), onward, ret);
        var service = CreateService(db);

        var create = await service.CreateAsync(1, RoundTripRequest(1, 2), block: false);
        Assert.True(create.Success);
        var primaryId = create.Booking!.BookingId;
        var seatsBefore = (await db.Flights.FindAsync(1))!.EconomySeats;

        var overrideResult = await service.OverrideStatusAsync(primaryId, BookingStatus.Cancelled, "admin#1");

        Assert.True(overrideResult.Success);
        var group = await db.Bookings.Where(b => b.ItineraryId != null).ToListAsync();
        Assert.All(group, b => Assert.Equal(BookingStatus.Cancelled, b.BookingStatus));
        Assert.Equal(seatsBefore + 1, (await db.Flights.FindAsync(1))!.EconomySeats);
    }

    // H — the MVC Reports controller uses the session-based admin gate (Admin + Clerk), not the JWT policy.
    [Fact]
    public void ReportsController_UsesSessionAdminGate()
    {
        var attr = typeof(ReportsController).GetCustomAttributes(true)
            .OfType<AdminAuthorizeAttribute>().Single();
        var roles = attr.GetType().GetField("_allowedRoles", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .GetValue(attr) as UserRole[];
        Assert.NotNull(roles);
        Assert.Contains(UserRole.Admin, roles!);
        Assert.Contains(UserRole.Clerk, roles!);
    }
}