#pragma warning disable CS1998, xUnit1031, CS8767
using System.Collections.Concurrent;
using System.Security.Claims;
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

// Minimal in-memory ISession so controller actions that read HttpContext.Session can be unit-tested.
public sealed class FakeSession : ISession
{
    private readonly ConcurrentDictionary<string, byte[]> _data = new();
    public string Id { get; } = Guid.NewGuid().ToString("N");
    public bool IsAvailable => true;
    public IEnumerable<string> Keys => _data.Keys;
    public string? this[string key]
    {
        get => _data.TryGetValue(key, out var v) ? System.Text.Encoding.UTF8.GetString(v) : null;
        set => _data[key] = value is null ? System.Text.Encoding.UTF8.GetBytes("") : System.Text.Encoding.UTF8.GetBytes(value);
    }
    public void Clear() => _data.Clear();
    public Task CommitAsync(CancellationToken ct = default) => Task.CompletedTask;
    public Task LoadAsync(CancellationToken ct = default) => Task.CompletedTask;
    public void Remove(string key) => _data.TryRemove(key, out _);
    public void Set(string key, byte[] value) => _data[key] = value;
    public bool TryGetValue(string key, out byte[]? value)
    {
        if (_data.TryGetValue(key, out var v)) { value = v; return true; }
        value = null; return false;
    }
}

public class Phase22ReviewTests
{
    private static ApplicationDbContext CreateDb(string name, params object[] seed)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(name)
            .Options;
        var db = new ApplicationDbContext(options);
        db.AddRange(seed);
        db.SaveChanges();
        return db;
    }

    private static ReservationService CreateService(ApplicationDbContext db)
        => new(db, new SandboxPaymentGateway(NullLogger<SandboxPaymentGateway>.Instance));

    private static User User(int miles = 1000) => new()
    {
        UserId = 1, Email = "test@example.com", Password = "TestPass123!", FirstName = "Test", LastName = "User", SkyMiles = miles
    };

    private static City City(int id, string name) => new() { CityId = id, CityName = name };

    private static Flight Flight(int id, string number, int origin, int destination, DateTime date, TimeSpan dep, TimeSpan arr, decimal price = 500m) => new()
    {
        FlightId = id, FlightNumber = number, OriginCityId = origin, DestinationCityId = destination,
        DepartureDate = date, DepartureTime = dep, ArrivalTime = arr, Duration = "2h 00m",
        EconomySeats = 100, BusinessSeats = 10, TicketPrice = price
    };

    private static CancellationRule FullRefundRule() => new()
    {
        MinimumDaysBeforeDeparture = 0, MaximumDaysBeforeDeparture = null, RefundPercentage = 100
    };

    private static BookingRequest RoundTripRequest(int onwardId, int returnId, DateTime? returnDate = null) => new()
    {
        FlightId = onwardId, ReturnFlightId = returnId, ReturnDate = returnDate,
        NumberOfAdults = 1, SeatClassId = 1, TripType = TripType.RoundTrip,
        IdempotencyKey = Guid.NewGuid().ToString("N"),
        Passengers = { new PassengerInput { FirstName = "Ada", LastName = "Lovelace" } }
    };

    private static BookingController CreateController(ApplicationDbContext db, int userId = 1)
    {
        var flightSearch = new FlightSearchService(db);
        var service = new ReservationService(db, new SandboxPaymentGateway(NullLogger<SandboxPaymentGateway>.Instance));
        var controller = new BookingController(db, service, flightSearch);
        var http = new DefaultHttpContext();
        http.Session = new FakeSession();
        http.Session.SetInt32("UserId", userId);
        controller.ControllerContext = new ControllerContext { HttpContext = http };
        return controller;
    }

    // Issue 6 — a round-trip validation error re-render must repopulate the return-flight dropdown
    // (ViewBag.ReturnFlights) and preserve the selected return date (ViewBag.ReturnDate).
    [Fact]
    public async Task PassengerDetails_RoundTripError_RerenderPreservesReturnDropdownAndDate()
    {
        var day = DateTime.Today.AddDays(30);
        var onward = Flight(1, "AR001", 1, 2, day, new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0));
        var ret = Flight(2, "AR002", 2, 1, day.AddDays(7), new TimeSpan(16, 0, 0), new TimeSpan(18, 0, 0));
        await using var db = CreateDb(Guid.NewGuid().ToString("N"), User(), City(1, "A"), City(2, "B"), onward, ret);
        var controller = CreateController(db);

        // Invalid return flight id forces a ModelState error → the Create re-render path.
        var request = new BookingRequest
        {
            FlightId = 1, ReturnFlightId = 999, ReturnDate = day.AddDays(7),
            NumberOfAdults = 1, SeatClassId = 1, TripType = TripType.RoundTrip,
            IdempotencyKey = Guid.NewGuid().ToString("N"),
            Passengers = { new PassengerInput { FirstName = "Ada", LastName = "Lovelace" } }
        };

        var result = await controller.PassengerDetails(request);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("Create", view.ViewName);
        Assert.Equal(day.AddDays(7), Assert.IsType<DateTime>(controller.ViewBag.ReturnDate));
        var returnFlights = Assert.IsType<List<FlightItinerary>>(controller.ViewBag.ReturnFlights);
        Assert.NotEmpty(returnFlights);
    }

    // Payment idempotency — same key with a DIFFERENT amount must be rejected with 409, not replayed.
    [Fact]
    public async Task PaymentController_Charge_SameKeyDifferentAmount_ReturnsConflict()
    {
        var day = DateTime.Today.AddDays(30);
        var flight = Flight(1, "AR001", 1, 2, day, new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0));
        var booking = new Booking
        {
            BookingId = 1, UserId = 1, FlightId = 1, BookingType = BookingType.Confirmed, BookingStatus = BookingStatus.Active,
            NumberOfAdults = 1, SeatClassId = 1, TotalPrice = 500m, DepartureDate = day
        };
        var existing = new Payment
        {
            PaymentId = 1, BookingId = 1, Amount = 500m, CreditCardNumberMasked = "****",
            TransactionType = PaymentTransactionType.Charge, Status = PaymentStatus.Completed, IdempotencyKey = "charge:1:k1"
        };
        await using var db = CreateDb(Guid.NewGuid().ToString("N"), User(), City(1, "A"), City(2, "B"), flight, booking, existing);

        var http = new DefaultHttpContext();
        http.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, "1"), new Claim(ClaimTypes.Role, "Admin")
        }, "test"));
        var controller = new PaymentController(db, new SandboxPaymentGateway(NullLogger<SandboxPaymentGateway>.Instance))
        {
            ControllerContext = new ControllerContext { HttpContext = http }
        };

        // Same key, different amount → 409 Conflict.
        var result = await controller.Charge(new PaymentOperationRequest(1, 400m, "k1"));

        Assert.IsType<ConflictObjectResult>(result);
    }

    // Repeated reinstatement — a second override is a no-op: no second charge, no double SkyMiles.
    [Fact]
    public async Task OverrideStatus_RepeatedReinstatement_NoDoubleChargeOrMiles()
    {
        var day = DateTime.Today.AddDays(30);
        var onward = Flight(1, "AR001", 1, 2, day, new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0));
        var ret = Flight(2, "AR002", 2, 1, day.AddDays(7), new TimeSpan(16, 0, 0), new TimeSpan(18, 0, 0));
        await using var db = CreateDb(Guid.NewGuid().ToString("N"), User(1000), City(1, "A"), City(2, "B"), onward, ret, FullRefundRule());
        var service = CreateService(db);

        var create = await service.CreateAsync(1, RoundTripRequest(1, 2), block: false);
        var primaryId = create.Booking!.BookingId;
        await service.OverrideStatusAsync(primaryId, BookingStatus.Cancelled, "admin#1");

        var first = await service.OverrideStatusAsync(primaryId, BookingStatus.Active, "admin#1");
        var second = await service.OverrideStatusAsync(primaryId, BookingStatus.Active, "admin#1");

        Assert.True(first.Success);
        Assert.True(second.Success);
        // The reinstatement charge idempotency key is derived from the cancellation operation key
        // (cancel:{bookingId}:{seq}) → "reinstate:cancel:{bookingId}:{seq}".
        Assert.Equal(1, await db.Payments.CountAsync(p => p.IdempotencyKey == $"reinstate:cancel:{primaryId}:1"));
        Assert.Equal(1900, (await db.Users.FindAsync(1))!.SkyMiles); // awarded exactly once
    }

    // Concurrent reinstatement — two simultaneous overrides yield exactly one charge and one award.
    [Fact]
    public async Task OverrideStatus_ConcurrentReinstatement_SingleChargeAndAward()
    {
        var dbName = Guid.NewGuid().ToString("N");
        var day = DateTime.Today.AddDays(30);
        var onward = Flight(1, "AR001", 1, 2, day, new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0));
        var ret = Flight(2, "AR002", 2, 1, day.AddDays(7), new TimeSpan(16, 0, 0), new TimeSpan(18, 0, 0));

        await using var seed = CreateDb(dbName, User(1000), City(1, "A"), City(2, "B"), onward, ret, FullRefundRule());
        var seedService = CreateService(seed);
        var create = await seedService.CreateAsync(1, RoundTripRequest(1, 2), block: false);
        var primaryId = create.Booking!.BookingId;
        await seedService.OverrideStatusAsync(primaryId, BookingStatus.Cancelled, "admin#1");

        // Two independent contexts over the same named InMemory store, released together.
        await using var db1 = CreateDb(dbName);
        await using var db2 = CreateDb(dbName);
        var s1 = CreateService(db1);
        var s2 = CreateService(db2);
        var barrier = new Barrier(2);
        async Task<(bool, string)> Run(ReservationService s)
        {
            barrier.SignalAndWait();
            var r = await s.OverrideStatusAsync(primaryId, BookingStatus.Active, "admin#1");
            return (r.Success, r.Message);
        }
        var t1 = Task.Run(() => Run(s1));
        var t2 = Task.Run(() => Run(s2));
        await Task.WhenAll(t1, t2);

        await using var verify = CreateDb(dbName);
        Assert.Equal(1, await verify.Payments.CountAsync(p => p.IdempotencyKey == $"reinstate:cancel:{primaryId}:1"));
        Assert.Equal(1900, (await verify.Users.FindAsync(1))!.SkyMiles);
        var group = await verify.Bookings.Where(b => b.ItineraryId != null).ToListAsync();
        Assert.All(group, b => Assert.Equal(BookingStatus.Active, b.BookingStatus));
    }
}