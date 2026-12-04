#pragma warning disable CS1998, xUnit1031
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

// Phase 23 — admin reinstatement validation (P1C) and payment idempotency
// operation-detail comparison (P1E).
public class Phase23ReinstatementValidationTests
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

    private static CancellationRule Rule(decimal pct) => new()
    {
        MinimumDaysBeforeDeparture = 0, MaximumDaysBeforeDeparture = null, RefundPercentage = pct
    };

    private static BookingRequest OneWayRequest(int flightId) => new()
    {
        FlightId = flightId, NumberOfAdults = 1, SeatClassId = 1,
        IdempotencyKey = Guid.NewGuid().ToString("N"),
        Passengers = { new PassengerInput { FirstName = "Ada", LastName = "Lovelace" } }
    };

    private static PaymentController CreatePaymentController(ApplicationDbContext db, int userId = 1, string role = "Admin")
    {
        var http = new DefaultHttpContext();
        http.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
            new Claim(ClaimTypes.Role, role)
        }, "test"));
        return new PaymentController(db, new SandboxPaymentGateway(NullLogger<SandboxPaymentGateway>.Instance))
        {
            ControllerContext = new ControllerContext { HttpContext = http }
        };
    }

    // A flight that became unavailable after cancellation must reject reinstatement
    // without changing seats, balances or booking statuses.
    [Fact]
    public async Task OverrideStatus_ReinstateRejected_WhenFlightCancelledAfterCancel()
    {
        var day = DateTime.Today.AddDays(30);
        var onward = Flight(1, "AR001", 1, 2, day, new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0));
        await using var db = CreateDb(Guid.NewGuid().ToString("N"), User(1000), City(1, "A"), City(2, "B"), onward, Rule(100));
        var service = CreateService(db);
        var create = await service.CreateAsync(1, OneWayRequest(1), block: false);
        var bookingId = create.Booking!.BookingId;
        var milesAfterPurchase = (await db.Users.FindAsync(1))!.SkyMiles;

        var cancel = await service.CancelAsync(1, bookingId);
        Assert.True(cancel.Success, cancel.Message);
        var milesAfterCancel = (await db.Users.FindAsync(1))!.SkyMiles;

        // The flight becomes unavailable after the cancellation.
        var flight = await db.Flights.FindAsync(1);
        flight!.FlightStatus = FlightStatus.Cancelled;
        await db.SaveChangesAsync();

        var restore = await service.OverrideStatusAsync(bookingId, BookingStatus.Active, "admin#1");
        Assert.False(restore.Success);
        // Nothing changed: still cancelled, no recharge, no re-award, no reinstatement op.
        Assert.Equal(BookingStatus.Cancelled, (await db.Bookings.FindAsync(bookingId))!.BookingStatus);
        Assert.Equal(milesAfterCancel, (await db.Users.FindAsync(1))!.SkyMiles);
        Assert.Equal(1, await db.Payments.CountAsync(p => p.TransactionType == PaymentTransactionType.Refund));
        Assert.Equal(0, await db.LifecycleOperations.CountAsync(x => x.OperationType == LifecycleOperationType.Reinstatement));
        Assert.Equal(milesAfterPurchase - (int)create.Booking!.TotalPrice, milesAfterCancel);
    }

    // A flight that departed after cancellation must reject reinstatement.
    [Fact]
    public async Task OverrideStatus_ReinstateRejected_WhenFlightDepartedAfterCancel()
    {
        var day = DateTime.Today.AddDays(30);
        var onward = Flight(1, "AR001", 1, 2, day, new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0));
        await using var db = CreateDb(Guid.NewGuid().ToString("N"), User(1000), City(1, "A"), City(2, "B"), onward, Rule(100));
        var service = CreateService(db);
        var create = await service.CreateAsync(1, OneWayRequest(1), block: false);
        var bookingId = create.Booking!.BookingId;
        await service.CancelAsync(1, bookingId);

        var flight = await db.Flights.FindAsync(1);
        flight!.DepartureDate = DateTime.Today.AddDays(-1);
        await db.SaveChangesAsync();

        var restore = await service.OverrideStatusAsync(bookingId, BookingStatus.Active, "admin#1");
        Assert.False(restore.Success);
        Assert.Equal(BookingStatus.Cancelled, (await db.Bookings.FindAsync(bookingId))!.BookingStatus);
    }

    // Insufficient inventory after cancellation must reject reinstatement.
    [Fact]
    public async Task OverrideStatus_ReinstateRejected_WhenInsufficientSeatsAfterCancel()
    {
        var day = DateTime.Today.AddDays(30);
        var onward = Flight(1, "AR001", 1, 2, day, new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0));
        await using var db = CreateDb(Guid.NewGuid().ToString("N"), User(1000), City(1, "A"), City(2, "B"), onward, Rule(100));
        var service = CreateService(db);
        var create = await service.CreateAsync(1, OneWayRequest(1), block: false);
        var bookingId = create.Booking!.BookingId;
        await service.CancelAsync(1, bookingId);

        // The cabin is now full.
        var flight = await db.Flights.FindAsync(1);
        flight!.EconomySeats = 0;
        await db.SaveChangesAsync();

        var restore = await service.OverrideStatusAsync(bookingId, BookingStatus.Active, "admin#1");
        Assert.False(restore.Success);
        Assert.Equal(BookingStatus.Cancelled, (await db.Bookings.FindAsync(bookingId))!.BookingStatus);
    }

    // A booking with no cancellation operation history (legacy/manual data) cannot be
    // reinstated through the override path.
    [Fact]
    public async Task OverrideStatus_ReinstateRejected_WhenNoCancellationHistory()
    {
        var day = DateTime.Today.AddDays(30);
        var onward = Flight(1, "AR001", 1, 2, day, new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0));
        var booking = new Booking
        {
            BookingId = 1, UserId = 1, FlightId = 1, BookingType = BookingType.Confirmed, BookingStatus = BookingStatus.Cancelled,
            NumberOfAdults = 1, SeatClassId = 1, TotalPrice = 500m, DepartureDate = day
        };
        await using var db = CreateDb(Guid.NewGuid().ToString("N"), User(1000), City(1, "A"), City(2, "B"), onward, Rule(100), booking);
        var service = CreateService(db);

        var restore = await service.OverrideStatusAsync(1, BookingStatus.Active, "admin#1");
        Assert.False(restore.Success);
        Assert.Equal("No cancellation history found for this booking.", restore.Message);
        Assert.Equal(BookingStatus.Cancelled, (await db.Bookings.FindAsync(1))!.BookingStatus);
    }

    // Same idempotency key + same amount but a DIFFERENT operation type must be a 409,
    // never a silent success.
    [Fact]
    public async Task PaymentController_Charge_SameKeyDifferentOperationType_ReturnsConflict()
    {
        var day = DateTime.Today.AddDays(30);
        var flight = Flight(1, "AR001", 1, 2, day, new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0));
        var booking = new Booking
        {
            BookingId = 1, UserId = 1, FlightId = 1, BookingType = BookingType.Confirmed, BookingStatus = BookingStatus.Active,
            NumberOfAdults = 1, SeatClassId = 1, TotalPrice = 500m, DepartureDate = day
        };
        // A completed REFUND already owns this scoped key.
        var existingRefund = new Payment
        {
            PaymentId = 1, BookingId = 1, Amount = 500m, CreditCardNumberMasked = "****",
            TransactionType = PaymentTransactionType.Refund, Status = PaymentStatus.Completed,
            IdempotencyKey = "charge:1:k1"
        };
        await using var db = CreateDb(Guid.NewGuid().ToString("N"), User(), City(1, "A"), City(2, "B"), flight, booking, existingRefund);
        var controller = CreatePaymentController(db);

        var result = await controller.Charge(new PaymentOperationRequest(1, 500m, "k1"));
        Assert.IsType<ConflictObjectResult>(result);
    }

    // Same idempotency key + same amount but a DIFFERENT operation type must be a 409 for refunds too.
    [Fact]
    public async Task PaymentController_Refund_SameKeyDifferentOperationType_ReturnsConflict()
    {
        var day = DateTime.Today.AddDays(30);
        var flight = Flight(1, "AR001", 1, 2, day, new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0));
        var booking = new Booking
        {
            BookingId = 1, UserId = 1, FlightId = 1, BookingType = BookingType.Confirmed, BookingStatus = BookingStatus.Active,
            NumberOfAdults = 1, SeatClassId = 1, TotalPrice = 500m, DepartureDate = day
        };
        // A completed CHARGE already owns this scoped key.
        var existingCharge = new Payment
        {
            PaymentId = 1, BookingId = 1, Amount = 500m, CreditCardNumberMasked = "****",
            TransactionType = PaymentTransactionType.Charge, Status = PaymentStatus.Completed,
            IdempotencyKey = "refund:1:k1"
        };
        await using var db = CreateDb(Guid.NewGuid().ToString("N"), User(), City(1, "A"), City(2, "B"), flight, booking, existingCharge);
        var controller = CreatePaymentController(db);

        var result = await controller.Refund(new PaymentOperationRequest(1, 100m, "k1"));
        Assert.IsType<ConflictObjectResult>(result);
    }
}