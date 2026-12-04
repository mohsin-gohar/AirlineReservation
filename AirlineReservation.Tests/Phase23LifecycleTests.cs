#pragma warning disable CS1998
using AirlineReservation.Data;
using AirlineReservation.Models;
using AirlineReservation.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace AirlineReservation.Tests;

// Phase 23 — durable lifecycle operation identity, partial-refund SkyMiles
// consistency, admin reinstatement validation and payment idempotency detail checks.
public class Phase23LifecycleTests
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

    private static BookingRequest RoundTripRequest(int onwardId, int returnId) => new()
    {
        FlightId = onwardId, ReturnFlightId = returnId,
        NumberOfAdults = 1, SeatClassId = 1, TripType = TripType.RoundTrip,
        IdempotencyKey = Guid.NewGuid().ToString("N"),
        Passengers = { new PassengerInput { FirstName = "Ada", LastName = "Lovelace" } }
    };

    private static BookingRequest OneWayRequest(int flightId) => new()
    {
        FlightId = flightId, NumberOfAdults = 1, SeatClassId = 1,
        IdempotencyKey = Guid.NewGuid().ToString("N"),
        Passengers = { new PassengerInput { FirstName = "Ada", LastName = "Lovelace" } }
    };

    // Buy → cancel → reinstate: the reinstatement must reference the exact cancellation
    // operation, recollect its refund, and re-award exactly the reversed SkyMiles.
    [Fact]
    public async Task Lifecycle_BuyCancelReinstate_RoundTrip()
    {
        var day = DateTime.Today.AddDays(30);
        var onward = Flight(1, "AR001", 1, 2, day, new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0));
        var ret = Flight(2, "AR002", 2, 1, day.AddDays(7), new TimeSpan(16, 0, 0), new TimeSpan(18, 0, 0));
        await using var db = CreateDb(Guid.NewGuid().ToString("N"), User(1000), City(1, "A"), City(2, "B"), onward, ret, Rule(100));
        var service = CreateService(db);
        var create = await service.CreateAsync(1, RoundTripRequest(1, 2), block: false);
        Assert.True(create.Success, create.Message);
        var primaryId = create.Booking!.BookingId;
        var total = create.Booking.TotalPrice;
        var milesAfterPurchase = (await db.Users.FindAsync(1))!.SkyMiles;

        var cancel = await service.OverrideStatusAsync(primaryId, BookingStatus.Cancelled, "admin#1");
        Assert.True(cancel.Success, cancel.Message);
        var userAfterCancel = (await db.Users.FindAsync(1))!.SkyMiles;
        Assert.Equal(milesAfterPurchase - (int)total, userAfterCancel);

        var restore = await service.OverrideStatusAsync(primaryId, BookingStatus.Active, "admin#1");
        Assert.True(restore.Success, restore.Message);
        // Re-awarded exactly the reversed miles; a full refund reverses the whole purchase.
        Assert.Equal(milesAfterPurchase, (await db.Users.FindAsync(1))!.SkyMiles);

        // Durable lifecycle operations: one cancellation, one reinstatement referencing it.
        var ops = await db.LifecycleOperations.OrderBy(x => x.CreatedAt).ToListAsync();
        Assert.Equal(2, ops.Count);
        var cancelOp = ops.Single(x => x.OperationType == LifecycleOperationType.Cancellation);
        var reinstateOp = ops.Single(x => x.OperationType == LifecycleOperationType.Reinstatement);
        Assert.Equal($"cancel:{primaryId}:1", cancelOp.OperationKey);
        Assert.Equal(reinstateOp.ReversesOperationId, cancelOp.LifecycleOperationId);
        Assert.Equal($"reinstate:{cancelOp.OperationKey}", reinstateOp.OperationKey);
        // The refund payment is traceable via the cancellation operation key.
        var refundPayment = await db.Payments.SingleOrDefaultAsync(p => p.IdempotencyKey == $"refund:{cancelOp.OperationKey}");
        Assert.NotNull(refundPayment);
        Assert.Equal(total, refundPayment!.Amount);
        // The reinstatement recharge payment uses the reinstatement operation key.
        var recharge = await db.Payments.SingleOrDefaultAsync(p => p.IdempotencyKey == reinstateOp.OperationKey);
        Assert.NotNull(recharge);
        Assert.Equal(total, recharge!.Amount);
        // Exactly one of each.
        Assert.Equal(1, await db.Payments.CountAsync(p => p.IdempotencyKey == $"refund:{cancelOp.OperationKey}"));
        Assert.Equal(1, await db.Payments.CountAsync(p => p.IdempotencyKey == reinstateOp.OperationKey));
    }

    // Cancel → reinstate → cancel again: the second cancellation receives a new operation
    // identity and the next reinstatement must reference that new cancellation.
    [Fact]
    public async Task Lifecycle_SecondCycle_GetNewOperationIdentity()
    {
        var day = DateTime.Today.AddDays(30);
        var onward = Flight(1, "AR001", 1, 2, day, new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0));
        var ret = Flight(2, "AR002", 2, 1, day.AddDays(7), new TimeSpan(16, 0, 0), new TimeSpan(18, 0, 0));
        await using var db = CreateDb(Guid.NewGuid().ToString("N"), User(1000), City(1, "A"), City(2, "B"), onward, ret, Rule(100));
        var service = CreateService(db);
        var create = await service.CreateAsync(1, RoundTripRequest(1, 2), block: false);
        var primaryId = create.Booking!.BookingId;

        await service.OverrideStatusAsync(primaryId, BookingStatus.Cancelled, "admin#1");
        var r1 = await service.OverrideStatusAsync(primaryId, BookingStatus.Active, "admin#1");
        Assert.True(r1.Success, r1.Message);

        var cancel2 = await service.OverrideStatusAsync(primaryId, BookingStatus.Cancelled, "admin#2");
        Assert.True(cancel2.Success, cancel2.Message);
        var restore2 = await service.OverrideStatusAsync(primaryId, BookingStatus.Active, "admin#2");
        Assert.True(restore2.Success, restore2.Message);

        var ops = await db.LifecycleOperations.OrderBy(x => x.CreatedAt).ToListAsync();
        Assert.Equal(4, ops.Count);
        var cancelKeys = ops.Where(x => x.OperationType == LifecycleOperationType.Cancellation).Select(x => x.OperationKey).ToList();
        Assert.Equal(2, cancelKeys.Count);
        Assert.NotEqual(cancelKeys[0], cancelKeys[1]);
        Assert.Equal($"cancel:{primaryId}:1", cancelKeys[0]);
        Assert.Equal($"cancel:{primaryId}:2", cancelKeys[1]);
        // Each reinstatement references its own cancellation.
        foreach (var o in ops.Where(x => x.OperationType == LifecycleOperationType.Reinstatement))
        {
            var target = ops.Single(c => c.LifecycleOperationId == o.ReversesOperationId);
            Assert.Equal($"reinstate:{target.OperationKey}", o.OperationKey);
        }
    }

    // Repeating the same cancellation operation identity must be idempotent.
    [Fact]
    public async Task CancelAsync_RepeatedOperationIdentity_IsIdempotent()
    {
        var day = DateTime.Today.AddDays(30);
        var onward = Flight(1, "AR001", 1, 2, day, new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0));
        await using var db = CreateDb(Guid.NewGuid().ToString("N"), User(1000), City(1, "A"), City(2, "B"), onward, Rule(100));
        var service = CreateService(db);
        var create = await service.CreateAsync(1, OneWayRequest(1), block: false);
        var bookingId = create.Booking!.BookingId;

        var cancel = await service.CancelAsync(1, bookingId);
        Assert.True(cancel.Success, cancel.Message);
        var opKey = (await db.LifecycleOperations.SingleAsync(x => x.BookingId == bookingId)).OperationKey;

        // Repeat with the same operation identity.
        var replay = await service.CancelAsync(1, bookingId, opKey);
        Assert.True(replay.Success, replay.Message);
        Assert.Equal("No change.", replay.Message);
        // No new cancellation operation, no second refund.
        Assert.Equal(1, await db.LifecycleOperations.CountAsync(x => x.OperationType == LifecycleOperationType.Cancellation));
        Assert.Equal(1, await db.Payments.CountAsync(p => p.IdempotencyKey == $"refund:{opKey}"));
    }

    // A new cancellation (booking active again) gets a new operation identity; the old
    // identity stays bound to its original cancellation.
    [Fact]
    public async Task CancelAsync_NewCancellationAfterReinstatement_UsesNewIdentity()
    {
        var day = DateTime.Today.AddDays(30);
        var onward = Flight(1, "AR001", 1, 2, day, new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0));
        await using var db = CreateDb(Guid.NewGuid().ToString("N"), User(1000), City(1, "A"), City(2, "B"), onward, Rule(100));
        var service = CreateService(db);
        var create = await service.CreateAsync(1, OneWayRequest(1), block: false);
        var bookingId = create.Booking!.BookingId;

        await service.CancelAsync(1, bookingId);
        var cancelOp1 = await db.LifecycleOperations.SingleAsync(x => x.OperationType == LifecycleOperationType.Cancellation);
        // Reinstate requires the cancellation operation history; use the override path.
        var restore = await service.OverrideStatusAsync(bookingId, BookingStatus.Active, "admin#1");
        Assert.True(restore.Success, restore.Message);
        // Cancel again — a new operation identity must be derived.
        var cancel2 = await service.CancelAsync(1, bookingId);
        Assert.True(cancel2.Success, cancel2.Message);
        var ops = await db.LifecycleOperations.Where(x => x.OperationType == LifecycleOperationType.Cancellation).ToListAsync();
        Assert.Equal(2, ops.Count);
        Assert.NotEqual(cancelOp1.OperationKey, ops[1].OperationKey);
    }

    // Partial refund: the SkyMiles reversal must equal the refunded amount (proportional),
    // and reinstatement must re-add exactly that amount, not the full purchase price.
    [Fact]
    public async Task Lifecycle_PartialRefund_Reinstatement_RestoresOnlyReversedMiles()
    {
        var day = DateTime.Today.AddDays(30);
        var onward = Flight(1, "AR001", 1, 2, day, new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0));
        await using var db = CreateDb(Guid.NewGuid().ToString("N"), User(1000), City(1, "A"), City(2, "B"), onward, Rule(50));
        var service = CreateService(db);
        var create = await service.CreateAsync(1, OneWayRequest(1), block: false);
        var bookingId = create.Booking!.BookingId;
        var total = create.Booking.TotalPrice;
        var milesAfterPurchase = (await db.Users.FindAsync(1))!.SkyMiles;

        var cancel = await service.CancelAsync(1, bookingId);
        Assert.True(cancel.Success, cancel.Message);
        var expectedReversed = (int)Math.Round(cancel.Refund, MidpointRounding.AwayFromZero);
        Assert.Equal(milesAfterPurchase - expectedReversed, (await db.Users.FindAsync(1))!.SkyMiles);

        // Reinstate: re-award exactly the reversed miles.
        var restore = await service.OverrideStatusAsync(bookingId, BookingStatus.Active, "admin#1");
        Assert.True(restore.Success, restore.Message);
        Assert.Equal(milesAfterPurchase, (await db.Users.FindAsync(1))!.SkyMiles);
    }

    // A blocked booking has no refund and no SkyMiles; reinstatement must not recharge or award.
    [Fact]
    public async Task Lifecycle_BlockedBooking_ZeroRefund_ReinstatementChangesNothingFinancially()
    {
        var day = DateTime.Today.AddDays(30);
        var onward = Flight(1, "AR001", 1, 2, day, new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0));
        await using var db = CreateDb(Guid.NewGuid().ToString("N"), User(1000), City(1, "A"), City(2, "B"), onward, Rule(100));
        var service = CreateService(db);
        var create = await service.CreateAsync(1, OneWayRequest(1), block: true);
        var bookingId = create.Booking!.BookingId;
        var milesBefore = (await db.Users.FindAsync(1))!.SkyMiles;

        var cancel = await service.CancelAsync(1, bookingId);
        Assert.True(cancel.Success, cancel.Message);
        Assert.Equal(0m, cancel.Refund);
        Assert.Empty(await db.Payments.ToListAsync());

        var restore = await service.OverrideStatusAsync(bookingId, BookingStatus.Active, "admin#1");
        Assert.True(restore.Success, restore.Message);
        Assert.Equal(milesBefore, (await db.Users.FindAsync(1))!.SkyMiles);
        Assert.Empty(await db.Payments.ToListAsync());
    }
}
