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

public class Phase22RemediationTests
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

    private static User User(int miles = 1000) => new()
    {
        UserId = 1, Email = "test@example.com", Password = "TestPass123!", FirstName = "Test", LastName = "User", SkyMiles = miles
    };

    private static City City(int id, string name) => new() { CityId = id, CityName = name };

    private static Flight Flight(int id, string number, int origin, int destination, DateTime date, TimeSpan dep, TimeSpan arr,
        decimal price = 500m, FlightStatus status = FlightStatus.Scheduled) => new()
    {
        FlightId = id, FlightNumber = number, OriginCityId = origin, DestinationCityId = destination,
        DepartureDate = date, DepartureTime = dep, ArrivalTime = arr, Duration = "2h 00m",
        EconomySeats = 100, BusinessSeats = 10, TicketPrice = price, FlightStatus = status
    };

    private static BookingRequest RoundTripRequest(int onwardId, int returnId, DateTime? returnDate = null) => new()
    {
        FlightId = onwardId,
        ReturnFlightId = returnId,
        ReturnDate = returnDate,
        NumberOfAdults = 1,
        SeatClassId = 1,
        TripType = TripType.RoundTrip,
        IdempotencyKey = Guid.NewGuid().ToString("N"),
        Passengers = { new PassengerInput { FirstName = "Ada", LastName = "Lovelace" } }
    };

    private static CancellationRule FullRefundRule() => new()
    {
        MinimumDaysBeforeDeparture = 0, MaximumDaysBeforeDeparture = null, RefundPercentage = 100
    };

    // Issue 3 — a future-dated but cancelled outbound flight must be rejected by the service (API path).
    [Fact]
    public async Task CreateAsync_CancelledOutboundFlight_Rejected()
    {
        var day = DateTime.Today.AddDays(30);
        var flight = Flight(1, "AR001", 1, 2, day, new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0), status: FlightStatus.Cancelled);
        await using var db = CreateDb(User(), City(1, "A"), City(2, "B"), flight);
        var service = CreateService(db);

        var result = await service.CreateAsync(1, new BookingRequest
        {
            FlightId = 1, NumberOfAdults = 1, SeatClassId = 1, IdempotencyKey = Guid.NewGuid().ToString("N"),
            Passengers = { new PassengerInput { FirstName = "Ada", LastName = "Lovelace" } }
        }, block: false);

        Assert.False(result.Success);
        Assert.Contains("not available", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    // Issue 4 — a return departing before the onward leg ARRIVES is impossible and must be rejected.
    [Fact]
    public async Task CreateAsync_RoundTrip_ReturnBeforeOnwardArrival_Rejected()
    {
        var day = DateTime.Today.AddDays(30);
        var onward = Flight(1, "AR001", 1, 2, day, new TimeSpan(10, 0, 0), new TimeSpan(13, 0, 0)); // arrives 13:00
        var earlyReturn = Flight(2, "AR002", 2, 1, day, new TimeSpan(11, 0, 0), new TimeSpan(13, 0, 0)); // departs 11:00
        await using var db = CreateDb(User(), City(1, "A"), City(2, "B"), onward, earlyReturn);
        var service = CreateService(db);

        var result = await service.CreateAsync(1, RoundTripRequest(1, 2), block: false);

        Assert.False(result.Success);
        Assert.Contains("after the onward flight arrives", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    // Issue 4 — the selected return flight must fall on the requested return date.
    [Fact]
    public async Task CreateAsync_RoundTrip_ReturnDateMismatch_Rejected()
    {
        var day = DateTime.Today.AddDays(30);
        var onward = Flight(1, "AR001", 1, 2, day, new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0));
        var ret = Flight(2, "AR002", 2, 1, day.AddDays(7), new TimeSpan(16, 0, 0), new TimeSpan(18, 0, 0));
        await using var db = CreateDb(User(), City(1, "A"), City(2, "B"), onward, ret);
        var service = CreateService(db);

        // Requested return date is the onward date, but the return flight is a week later.
        var result = await service.CreateAsync(1, RoundTripRequest(1, 2, returnDate: day), block: false);

        Assert.False(result.Success);
        Assert.Contains("requested return date", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    // Issue 5 — rescheduling to a return that is not the reverse route must be rejected.
    [Fact]
    public async Task RescheduleRoundTrip_WrongReturnRoute_Rejected()
    {
        var day = DateTime.Today.AddDays(30);
        var onward = Flight(1, "AR001", 1, 2, day, new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0));
        var ret = Flight(2, "AR002", 2, 1, day.AddDays(7), new TimeSpan(16, 0, 0), new TimeSpan(18, 0, 0));
        var newOnward = Flight(3, "AR003", 1, 2, day.AddDays(1), new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0));
        var wrongReturn = Flight(4, "AR004", 1, 2, day.AddDays(8), new TimeSpan(16, 0, 0), new TimeSpan(18, 0, 0)); // not reversed
        await using var db = CreateDb(User(), City(1, "A"), City(2, "B"), onward, ret, newOnward, wrongReturn);
        var service = CreateService(db);

        var create = await service.CreateAsync(1, RoundTripRequest(1, 2), block: false);
        Assert.True(create.Success);

        var result = await service.RescheduleAsync(1, create.Booking!.BookingId, 3, 4);

        Assert.False(result.Success);
        Assert.Contains("depart from the new onward destination", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    // Issue 1 — reinstating a cancelled journey must re-charge the refunded amount and restore SkyMiles.
    [Fact]
    public async Task OverrideStatus_CancelledToActive_RechargesAndRestoresMiles()
    {
        var day = DateTime.Today.AddDays(30);
        var onward = Flight(1, "AR001", 1, 2, day, new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0));
        var ret = Flight(2, "AR002", 2, 1, day.AddDays(7), new TimeSpan(16, 0, 0), new TimeSpan(18, 0, 0));
        await using var db = CreateDb(User(1000), City(1, "A"), City(2, "B"), onward, ret, FullRefundRule());
        var service = CreateService(db);

        var create = await service.CreateAsync(1, RoundTripRequest(1, 2), block: false);
        Assert.True(create.Success);
        var primaryId = create.Booking!.BookingId;
        Assert.Equal(1900, (await db.Users.FindAsync(1))!.SkyMiles); // 1000 + 900 fare

        var cancel = await service.OverrideStatusAsync(primaryId, BookingStatus.Cancelled, "admin#1");
        Assert.True(cancel.Success);
        Assert.Equal(1000, (await db.Users.FindAsync(1))!.SkyMiles); // miles reversed

        var restore = await service.OverrideStatusAsync(primaryId, BookingStatus.Active, "admin#1");
        Assert.True(restore.Success);

        var user = await db.Users.FindAsync(1);
        Assert.Equal(1900, user!.SkyMiles); // miles re-awarded
        var reinstateCharge = await db.Payments.SingleOrDefaultAsync(p => p.IdempotencyKey == $"reinstate:cancel:{primaryId}:1");
        Assert.NotNull(reinstateCharge);
        Assert.Equal(900m, reinstateCharge!.Amount);
        var group = await db.Bookings.Where(b => b.ItineraryId != null).ToListAsync();
        Assert.All(group, b => Assert.Equal(BookingStatus.Active, b.BookingStatus));
    }

    // Issue 2 — repeating a charge idempotency key returns Ok even when the outstanding balance is now zero.
    [Fact]
    public async Task PaymentController_Charge_RepeatedKey_ReturnsOk()
    {
        var day = DateTime.Today.AddDays(30);
        var flight = Flight(1, "AR001", 1, 2, day, new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0));
        var booking = new Booking
        {
            BookingId = 1, UserId = 1, FlightId = 1, BookingType = BookingType.Confirmed, BookingStatus = BookingStatus.Active,
            NumberOfAdults = 1, SeatClassId = 1, TotalPrice = 500m, DepartureDate = day
        };
        var existingCharge = new Payment
        {
            PaymentId = 1, BookingId = 1, Amount = 500m, CreditCardNumberMasked = "****",
            TransactionType = PaymentTransactionType.Charge, Status = PaymentStatus.Completed,
            IdempotencyKey = "charge:1:k1"
        };
        await using var db = CreateDb(User(), City(1, "A"), City(2, "B"), flight, booking, existingCharge);

        var http = new DefaultHttpContext();
        http.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, "1"),
            new Claim(ClaimTypes.Role, "Admin")
        }, "test"));
        var controller = new PaymentController(db, new SandboxPaymentGateway(NullLogger<SandboxPaymentGateway>.Instance))
        {
            ControllerContext = new ControllerContext { HttpContext = http }
        };

        // Outstanding is 0 (500 charged), but the repeated key must short-circuit to Ok before the balance check.
        var result = await controller.Charge(new PaymentOperationRequest(1, 500m, "k1"));

        Assert.IsType<OkResult>(result);
    }
}