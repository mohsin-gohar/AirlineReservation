using AirlineReservation.Areas.Admin.Controllers;
using AirlineReservation.Controllers;
using AirlineReservation.Data;
using AirlineReservation.DTOs;
using AirlineReservation.Models;
using AirlineReservation.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace AirlineReservation.Tests;

// Phase 28 - MVC/API search parity and admin inventory guards.
public class Phase28SearchAndInventoryValidationTests
{
    private static ApplicationDbContext CreateDb(string name)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(name).Options;
        var db = new ApplicationDbContext(options);
        db.Cities.AddRange(new City { CityId = 1, CityName = "A" }, new City { CityId = 2, CityName = "B" });
        db.Flights.Add(new Flight { FlightId = 1, FlightNumber = "AR1", OriginCityId = 1, DestinationCityId = 2, DepartureDate = DateTime.Today.AddDays(10), DepartureTime = new TimeSpan(10, 0, 0), ArrivalTime = new TimeSpan(12, 0, 0), Duration = "2h", EconomySeats = 10, BusinessSeats = 2, TicketPrice = 100m });
        db.Bookings.Add(new Booking { BookingId = 1, UserId = 1, FlightId = 1, BookingType = BookingType.Confirmed, BookingStatus = BookingStatus.Active, NumberOfAdults = 3, SeatClassId = 1, TotalPrice = 300m, DepartureDate = DateTime.Today.AddDays(10) });
        db.SaveChanges();
        return db;
    }

    private static FlightSearchController SearchController(ApplicationDbContext db) => new(db, new FlightSearchService(db));

    private static AdminFlightController AdminController(ApplicationDbContext db)
    {
        var http = new DefaultHttpContext();
        return new AdminFlightController(db) { ControllerContext = new ControllerContext { HttpContext = http } };
    }

    [Fact]
    public async Task ApiSearch_DepartureBeyondHorizon_IsRejected()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        var request = new FlightSearchRequest("A", "B", DateTime.Today.AddDays(FlightSearchService.MaxSearchHorizonDays + 1), null);
        var result = await SearchController(db).Search(request);
        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task ApiSearch_IdenticalOriginAndDestination_IsRejected()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        var request = new FlightSearchRequest("A", "A", DateTime.Today.AddDays(5), null);
        var result = await SearchController(db).Search(request);
        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Theory]
    [InlineData(0, 0, 0)]   // no adult
    [InlineData(1, 0, 99)]  // total > 99
    public async Task ApiSearch_InvalidPassengerCounts_AreRejected(int adults, int children, int seniors)
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        var request = new FlightSearchRequest("A", "B", DateTime.Today.AddDays(5), null, Adults: adults, Children: children, Seniors: seniors);
        var result = await SearchController(db).Search(request);
        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task ApiSearch_UnknownSeatClass_IsNotSilentlyEconomy()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        var request = new FlightSearchRequest("A", "B", DateTime.Today.AddDays(5), null, SeatClass: "First");
        var result = await SearchController(db).Search(request);
        var bad = Assert.IsType<BadRequestObjectResult>(result);
        Assert.Contains("seat class", bad.Value!.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AdminSeats_CannotInflateAvailabilityBeyondCapacity()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        // Capacity implied = available 10 + booked 3 = 13; 14 must be rejected.
        var result = await AdminController(db).Seats(1, new SeatAdjustmentRequest(14, 2));
        Assert.IsType<BadRequestObjectResult>(result);
        Assert.Equal(10, (await db.Flights.SingleAsync()).EconomySeats);
    }

    [Fact]
    public async Task AdminSeats_CanReleaseToZero_OrSetWithinCapacity()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        Assert.IsType<OkObjectResult>(await AdminController(db).Seats(1, new SeatAdjustmentRequest(13, 2))); // exactly capacity
        Assert.Equal(13, (await db.Flights.SingleAsync()).EconomySeats);
        Assert.IsType<OkObjectResult>(await AdminController(db).Seats(1, new SeatAdjustmentRequest(0, 0)));   // release
    }

    [Fact]
    public async Task ConnectingBooking_WithTooManyLegs_IsRejected()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        var request = new BookingRequest
        {
            LegFlightIds = new List<int> { 1, 2, 3, 4, 5 }, // MaxJourneyLegs is 4
            NumberOfAdults = 1,
            Passengers = { new PassengerInput { FirstName = "A", LastName = "B" } }
        };
        var result = await TestServices.Reservation(db).CreateAsync(1, request, block: true);
        Assert.False(result.Success);
        Assert.Contains("at most", result.Message);
    }

    [Fact]
    public async Task AdminSeats_NegativeValues_AreRejected()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        Assert.IsType<BadRequestObjectResult>(await AdminController(db).Seats(1, new SeatAdjustmentRequest(-1, 2)));
    }
}
