using System.Reflection;
using AirlineReservation.Data;
using AirlineReservation.Models;
using AirlineReservation.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace AirlineReservation.Tests;

// Phase 28 - demo seeding is explicit, idempotent, and never overwrites booked flights.
// Real SQL Server seeding is NOT verified here (no SQL Server available); this validates the
// decision logic against the InMemory provider.
public class Phase28DemoSeedingTests
{
    private static ApplicationDbContext CreateDb(string name, params object[] seed)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(name).Options;
        var db = new ApplicationDbContext(options);
        db.AddRange(seed);
        db.SaveChanges();
        return db;
    }

    private static Flight PastFlight(int id) => new()
    {
        FlightId = id, FlightNumber = $"AR{id:000}", OriginCityId = 1, DestinationCityId = 2,
        DepartureDate = DateTime.Today.AddDays(-30), DepartureTime = new TimeSpan(10, 0, 0),
        ArrivalTime = new TimeSpan(12, 0, 0), Duration = "2h", EconomySeats = 10, BusinessSeats = 2, TicketPrice = 100m
    };

    private static DbInitializer Initializer(Dictionary<string, string?> settings, string env = "Production")
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return new DbInitializer(new ThrowingScopeFactory(), NullLogger<DbInitializer>.Instance, config, new FakeEnv(env));
    }

    private static Task RunAsync(DbInitializer initializer, ApplicationDbContext db, bool isInMemory)
    {
        var method = typeof(DbInitializer).GetMethod("EnsureDemoFlightsInHorizonAsync", BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new InvalidOperationException("Demo seeding method not found.");
        return (Task)method.Invoke(initializer, new object[] { db, isInMemory, CancellationToken.None })!;
    }

    [Fact]
    public async Task EmptyDemoDatabase_PastFlightsAreMovedIntoTheHorizon()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"), PastFlight(1));
        await RunAsync(Initializer(new() { ["Seed:DemoFlights"] = "true" }), db, isInMemory: false);
        var flight = await db.Flights.SingleAsync();
        Assert.True(flight.DepartureDate.Date >= DateTime.Today);
        Assert.True(flight.DepartureDate.Date <= DateTime.Today.AddDays(FlightSearchService.MaxSearchHorizonDays));
    }

    [Fact]
    public async Task BookedPastFlight_IsNeverModified()
    {
        var booked = PastFlight(1);
        var booking = new Booking { BookingId = 1, UserId = 1, FlightId = 1, BookingType = BookingType.Confirmed, BookingStatus = BookingStatus.Active, NumberOfAdults = 1, SeatClassId = 1, TotalPrice = 100m, DepartureDate = booked.Departure };
        await using var db = CreateDb(Guid.NewGuid().ToString("N"), booked, booking);
        var original = booked.DepartureDate;
        await RunAsync(Initializer(new() { ["Seed:DemoFlights"] = "true" }), db, isInMemory: false);
        Assert.Equal(original, (await db.Flights.SingleAsync()).DepartureDate);
    }

    [Fact]
    public async Task Seeding_IsIdempotent_WhenFutureFlightsExist()
    {
        var future = PastFlight(1);
        future.DepartureDate = DateTime.Today.AddDays(10);
        await using var db = CreateDb(Guid.NewGuid().ToString("N"), future);
        var original = future.DepartureDate;
        await RunAsync(Initializer(new() { ["Seed:DemoFlights"] = "true" }), db, isInMemory: false);
        Assert.Equal(original, (await db.Flights.SingleAsync()).DepartureDate);
    }

    [Fact]
    public async Task WithoutOptIn_NonInMemoryDatabase_IsNotSeeded()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"), PastFlight(1));
        var original = (await db.Flights.SingleAsync()).DepartureDate;
        await RunAsync(Initializer(new() { ["Seed:DemoFlights"] = "false" }), db, isInMemory: false);
        Assert.Equal(original, (await db.Flights.SingleAsync()).DepartureDate);
    }

    private sealed class ThrowingScopeFactory : IServiceScopeFactory
    {
        public IServiceScope CreateScope() => throw new InvalidOperationException("Scope is not used by demo seeding.");
    }

    private sealed class FakeEnv(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "AirlineReservation.Tests";
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
