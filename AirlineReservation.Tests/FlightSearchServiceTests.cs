using AirlineReservation.Data;
using AirlineReservation.Models;
using AirlineReservation.Services;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Tests;

public class FlightSearchServiceTests
{
    private static ApplicationDbContext NewDb() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase($"AirlineReservationTests-{Guid.NewGuid()}").Options);

    private static FlightSearchService NewService(ApplicationDbContext db) => new(db);

    private static Flight Flight(int id, string number, int originCityId, int destinationCityId, DateTime departureDate, TimeSpan departureTime, TimeSpan arrivalTime, int economySeats, int businessSeats, decimal ticketPrice) => new()
    {
        FlightId = id,
        FlightNumber = number,
        OriginCityId = originCityId,
        DestinationCityId = destinationCityId,
        DepartureDate = departureDate,
        DepartureTime = departureTime,
        ArrivalTime = arrivalTime,
        Duration = "1h 0m",
        EconomySeats = economySeats,
        BusinessSeats = businessSeats,
        TicketPrice = ticketPrice,
        FlightStatus = FlightStatus.Scheduled
    };

    [Fact]
    public async Task FlightSearchService_FindsDirectFlightWithAvailableSeats()
    {
        using var db = NewDb();
        db.Flights.Add(Flight(1, "AR101", 1, 2, DateTime.Today.AddDays(10), new TimeSpan(8, 0, 0), new TimeSpan(11, 15, 0), 120, 20, 329.99m));
        await db.SaveChangesAsync();

        var results = await NewService(db).SearchAsync(1, 2, DateTime.Today.AddDays(10), null, FlightSearchService.EconomySeatClassId, 2, 2, 0, 0);

        var itinerary = Assert.Single(results);
        Assert.True(itinerary.IsDirect);
        Assert.Single(itinerary.Legs);
        Assert.Equal(2, itinerary.TravelerCount);
        Assert.Equal(659.98m, itinerary.TotalPrice);
    }

    [Fact]
    public async Task FlightSearchService_ReturnsEmptyWhenNoFlightSchedulesOnDate()
    {
        using var db = NewDb();
        db.Flights.Add(Flight(1, "AR101", 1, 2, DateTime.Today.AddDays(10), new TimeSpan(8, 0, 0), new TimeSpan(11, 15, 0), 120, 20, 329.99m));
        await db.SaveChangesAsync();

        var results = await NewService(db).SearchAsync(1, 3, DateTime.Today.AddDays(10), null, FlightSearchService.EconomySeatClassId, 1, 1, 0, 0);

        Assert.Empty(results);
    }

    [Fact]
    public async Task FlightSearchService_RequiresSufficientSeatInventory()
    {
        using var db = NewDb();
        db.Flights.Add(Flight(1, "AR101", 1, 2, DateTime.Today.AddDays(10), new TimeSpan(8, 0, 0), new TimeSpan(11, 15, 0), 1, 20, 329.99m));
        await db.SaveChangesAsync();

        var results = await NewService(db).SearchAsync(1, 2, DateTime.Today.AddDays(10), null, FlightSearchService.EconomySeatClassId, 2, 2, 0, 0);

        Assert.Empty(results);
    }

    [Fact]
    public async Task FlightSearchService_FindsValidConnectingRouteWithStopover()
    {
        using var db = NewDb();
        db.Flights.AddRange(
            Flight(1, "AR101", 1, 2, DateTime.Today.AddDays(10), new TimeSpan(10, 0, 0), new TimeSpan(13, 0, 0), 100, 10, 329.99m),
            Flight(2, "AR202", 2, 4, DateTime.Today.AddDays(10), new TimeSpan(14, 0, 0), new TimeSpan(18, 0, 0), 100, 10, 279.99m));
        await db.SaveChangesAsync();

        var results = await NewService(db).SearchAsync(1, 4, DateTime.Today.AddDays(10), null, FlightSearchService.EconomySeatClassId, 2, 2, 0, 0);

        var itinerary = Assert.Single(results);
        Assert.Equal(2, itinerary.Legs.Count);
        Assert.Equal(1, itinerary.StopCount);
        Assert.False(itinerary.IsDirect);
    }

    [Fact]
    public async Task FlightSearchService_RejectsInvalidConnectionBelowMinimumConnectionTime()
    {
        using var db = NewDb();
        db.Flights.AddRange(
            Flight(1, "AR101", 1, 2, DateTime.Today.AddDays(10), new TimeSpan(10, 0, 0), new TimeSpan(13, 0, 0), 100, 10, 329.99m),
            Flight(2, "AR202", 2, 4, DateTime.Today.AddDays(10), new TimeSpan(13, 30, 0), new TimeSpan(17, 0, 0), 100, 10, 279.99m));
        await db.SaveChangesAsync();

        var results = await NewService(db).SearchAsync(1, 4, DateTime.Today.AddDays(10), null, FlightSearchService.EconomySeatClassId, 2, 2, 0, 0);

        Assert.Empty(results);
    }

    [Fact]
    public async Task FlightSearchService_ReturnsConfiguredFareWithAdvancePurchaseDiscount()
    {
        using var db = NewDb();
        db.Flights.AddRange(
            Flight(1, "AR101", 1, 2, DateTime.Today.AddDays(30), new TimeSpan(8, 0, 0), new TimeSpan(11, 15, 0), 120, 20, 100m),
            Flight(2, "AR202", 2, 4, DateTime.Today.AddDays(5), new TimeSpan(8, 0, 0), new TimeSpan(11, 15, 0), 120, 20, 100m));
        await db.SaveChangesAsync();

        var service = NewService(db);
        var earlyFare = await service.GetFareAsync(db.Flights.First(x => x.DepartureDate == DateTime.Today.AddDays(30)), FlightSearchService.EconomySeatClassId);
        var lateFare = await service.GetFareAsync(db.Flights.First(x => x.DepartureDate == DateTime.Today.AddDays(5)), FlightSearchService.EconomySeatClassId);

        Assert.Equal(90m, earlyFare);
        Assert.Equal(100m, lateFare);
    }

    [Fact]
    public async Task FlightSearchService_ResolvesNearestServicedCity()
    {
        using var db = NewDb();
        db.Cities.AddRange(
            new City { CityId = 1, CityName = "New York" },
            new City { CityId = 10, CityName = "Lahore", NearestServicedCityId = 1 });
        await db.SaveChangesAsync();

        var nearest = await NewService(db).FindNearestServicedCityAsync(10);

        var nearestCity = Assert.IsType<City>(nearest);
        Assert.Equal(1, nearestCity.CityId);
    }
}
