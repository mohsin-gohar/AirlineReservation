// The round-trip Results validation runs without awaiting any async work on that path.
#pragma warning disable CS1998, xUnit1031
using AirlineReservation.Controllers;
using AirlineReservation.Data;
using AirlineReservation.Models;
using AirlineReservation.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace AirlineReservation.Tests;

public class Phase20RemediationTests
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

    private static Flight Flight(DateTime departure, int originCityId = 1, int destinationCityId = 2) => new()
    {
        FlightId = 1, FlightNumber = "AR001", OriginCityId = originCityId, DestinationCityId = destinationCityId,
        DepartureDate = departure, DepartureTime = new TimeSpan(10, 0, 0), ArrivalTime = new TimeSpan(12, 0, 0),
        Duration = "2h 00m", EconomySeats = 100, BusinessSeats = 10, TicketPrice = 500m
    };

    private static Flight ReturnFlight(DateTime departure) => new()
    {
        FlightId = 2, FlightNumber = "AR002", OriginCityId = 2, DestinationCityId = 1,
        DepartureDate = departure, DepartureTime = new TimeSpan(16, 0, 0), ArrivalTime = new TimeSpan(18, 0, 0),
        Duration = "2h 00m", EconomySeats = 100, BusinessSeats = 10, TicketPrice = 400m
    };

    private static BookingRequest RoundTripRequest() => new()
    {
        FlightId = 1,
        ReturnFlightId = 2,
        NumberOfAdults = 1,
        SeatClassId = 1,
        TripType = TripType.RoundTrip,
        IdempotencyKey = Guid.NewGuid().ToString("N"),
        Passengers = { new PassengerInput { FirstName = "Ada", LastName = "Lovelace" } }
    };

    [Fact]
    public async Task CreateAsync_RoundTrip_PersistsItineraryLegRows()
    {
        var onward = DateTime.Today.AddDays(30);
        var back = onward.AddDays(7);
        await using var db = CreateDb(User(), City(1, "CityA"), City(2, "CityB"), Flight(onward), ReturnFlight(back));
        var service = CreateService(db);

        var result = await service.CreateAsync(1, RoundTripRequest(), block: false);

        Assert.True(result.Success);
        var itinerary = await db.Itineraries.SingleAsync();
        var legs = await db.ItineraryLegs.Where(x => x.ItineraryId == itinerary.ItineraryId).ToListAsync();
        Assert.Equal(2, legs.Count);
        Assert.Equal(new[] { 1, 2 }, legs.OrderBy(x => x.Sequence).Select(x => x.FlightId));
        Assert.All(legs, l => Assert.Null(l.StopoverCity));
        Assert.Equal(new[] { 0, 1 }, legs.OrderBy(x => x.Sequence).Select(x => x.Sequence));
    }

    [Fact]
    public async Task CreateAsync_Connecting_PersistsOrderedItineraryLegRows()
    {
        var day = DateTime.Today.AddDays(30);
        var leg1 = new Flight { FlightId = 1, FlightNumber = "AR001", OriginCityId = 1, DestinationCityId = 2,
            DepartureDate = day, DepartureTime = new TimeSpan(10, 0, 0), ArrivalTime = new TimeSpan(12, 0, 0),
            Duration = "2h 00m", EconomySeats = 100, BusinessSeats = 10, TicketPrice = 500m };
        var leg2 = new Flight { FlightId = 2, FlightNumber = "AR002", OriginCityId = 2, DestinationCityId = 3,
            DepartureDate = day, DepartureTime = new TimeSpan(13, 30, 0), ArrivalTime = new TimeSpan(15, 0, 0),
            Duration = "1h 30m", EconomySeats = 100, BusinessSeats = 10, TicketPrice = 300m };
        var request = new BookingRequest
        {
            FlightId = 1,
            LegFlightIds = new List<int> { 1, 2 },
            NumberOfAdults = 1,
            SeatClassId = 1,
            IdempotencyKey = Guid.NewGuid().ToString("N"),
            Passengers = { new PassengerInput { FirstName = "Ada", LastName = "Lovelace" } }
        };

        await using var db = CreateDb(User(), City(1, "CityA"), City(2, "CityB"), City(3, "CityC"), leg1, leg2);
        var service = CreateService(db);

        var result = await service.CreateAsync(1, request, block: false);

        Assert.True(result.Success);
        var itinerary = await db.Itineraries.SingleAsync();
        var legs = await db.ItineraryLegs.Where(x => x.ItineraryId == itinerary.ItineraryId).ToListAsync();
        Assert.Equal(2, legs.Count);
        Assert.Equal(new[] { 0, 1 }, legs.OrderBy(x => x.Sequence).Select(x => x.Sequence));
        Assert.Equal(1, legs[0].FlightId);
        Assert.Equal(2, legs[1].FlightId);
        Assert.Null(legs[0].StopoverCity);
        Assert.Equal("CityB", legs[1].StopoverCity);
    }

    [Fact]
    public async Task Logout_IsPostOnlyWithAntiforgery()
    {
        var method = typeof(AccountController).GetMethod("Logout");
        Assert.NotNull(method);
        Assert.Contains(method.GetCustomAttributes(true), a => a is HttpPostAttribute);
        Assert.Contains(method.GetCustomAttributes(true), a => a is ValidateAntiForgeryTokenAttribute);
    }

    [Fact]
    public void FlightResults_RoundTripWithoutReturnDate_AddsModelError()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        using var db = new ApplicationDbContext(options);
        var flightSearch = new FlightSearchService(db);
        var controller = new FlightController(db, flightSearch);
        var model = new FlightSearchViewModel
        {
            DepartureDate = DateTime.Today.AddDays(5),
            TripType = TripType.RoundTrip,
            Adults = 1,
            SeatClassId = FlightSearchService.EconomySeatClassId
        };

        controller.Results(model).GetAwaiter().GetResult();

        Assert.False(controller.ModelState.IsValid);
        Assert.Contains(controller.ModelState, e => e.Key == "ReturnDate");
    }
}
