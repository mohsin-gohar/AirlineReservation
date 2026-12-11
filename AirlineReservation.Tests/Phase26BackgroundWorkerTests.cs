#pragma warning disable CS1998
using AirlineReservation.Data;
using AirlineReservation.Models;
using AirlineReservation.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AirlineReservation.Tests;

// Phase 26 — background worker durable claims. Two independent DbContext instances simulate
// two application instances racing to process the same hold / notification. Exactly one may
// claim each unit of work, so seats are released once and a notification is delivered once.
public class Phase26BackgroundWorkerTests
{
    private static ApplicationDbContext CreateDb(string name, params object[] seed)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(name).Options;
        var db = new ApplicationDbContext(options);
        db.AddRange(seed);
        db.SaveChanges();
        return db;
    }

    private static City City(int id, string name) => new() { CityId = id, CityName = name };

    private static Flight Flight(int id, int origin, int destination, DateTime date) => new()
    {
        FlightId = id,
        FlightNumber = $"AR{id:000}",
        OriginCityId = origin,
        DestinationCityId = destination,
        DepartureDate = date,
        DepartureTime = new TimeSpan(10, 0, 0),
        ArrivalTime = new TimeSpan(12, 0, 0),
        Duration = "2h 00m",
        EconomySeats = 100,
        BusinessSeats = 10,
        TicketPrice = 500m
    };

    private static Booking ExpiredHold(int id, int flightId, int seats = 2) => new()
    {
        BookingId = id,
        UserId = 1,
        FlightId = flightId,
        BookingType = BookingType.Blocked,
        BookingStatus = BookingStatus.Active,
        NumberOfAdults = seats,
        SeatClassId = 1,
        TotalPrice = 0m,
        DepartureDate = DateTime.Today.AddDays(30),
        CreatedAt = DateTime.UtcNow.AddHours(-72)
    };

    private static Notification DueNotification(int id, DateTime scheduled) => new()
    {
        NotificationId = id,
        UserId = 1,
        BookingId = 1,
        Type = NotificationType.ConfirmationNotice,
        ScheduledSendDate = scheduled,
        Sent = false,
        Attempts = 0
    };

    private sealed class CountingDelivery : INotificationDelivery
    {
        public int Calls;
        public Task<NotificationDeliveryResult> SendAsync(Notification n, CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult(new NotificationDeliveryResult(true, null));
        }
    }

    [Fact]
    public async Task HoldExpiry_TwoInstances_SeatsReleasedExactlyOnce()
    {
        var dbName = Guid.NewGuid().ToString("N");
        var day = DateTime.Today.AddDays(30);
        var passenger = new Passenger { PassengerId = 1, BookingId = 1, FirstName = "Ada", LastName = "Lovelace" };
        var seat = new SeatAssignment { SeatAssignmentId = 1, FlightId = 1, PassengerId = 1, SeatClassId = 1, SeatNumber = "10A" };
        await using var seed = CreateDb(dbName, City(1, "A"), City(2, "B"), Flight(1, 1, 2, day), ExpiredHold(1, 1), passenger, seat);
        var before = (await seed.Flights.FindAsync(1))!.EconomySeats;

        // Two independent contexts = two application instances.
        await using var a = CreateDb(dbName);
        await using var b = CreateDb(dbName);
        var svcA = new ReservationBackgroundService(new StubScopeFactory(a), NullLogger<ReservationBackgroundService>.Instance);
        var svcB = new ReservationBackgroundService(new StubScopeFactory(b), NullLogger<ReservationBackgroundService>.Instance);

        await svcA.ProcessHoldExpiryForTestAsync(CancellationToken.None);
        await svcB.ProcessHoldExpiryForTestAsync(CancellationToken.None);

        await using var verify = CreateDb(dbName);
        var booking = await verify.Bookings.SingleAsync();
        Assert.Equal(BookingStatus.Cancelled, booking.BookingStatus);
        Assert.NotNull(booking.HoldReleasedAt);
        // Seats restored exactly once (2 passengers), not twice.
        Assert.Equal(before + 2, (await verify.Flights.FindAsync(1))!.EconomySeats);
        Assert.Empty(await verify.SeatAssignments.ToListAsync());
    }

    [Fact]
    public async Task Notification_TwoInstances_DeliveredOnce()
    {
        var dbName = Guid.NewGuid().ToString("N");
        var now = DateTime.UtcNow;
        await using var seed = CreateDb(dbName, DueNotification(1, now.AddMinutes(-5)));

        var delivery = new CountingDelivery();
        await using var a = CreateDb(dbName);
        await using var b = CreateDb(dbName);
        var svcA = new ReservationBackgroundService(new StubScopeFactory(a, delivery), NullLogger<ReservationBackgroundService>.Instance);
        var svcB = new ReservationBackgroundService(new StubScopeFactory(b, delivery), NullLogger<ReservationBackgroundService>.Instance);

        await svcA.ProcessNotificationsForTestAsync(CancellationToken.None);
        await svcB.ProcessNotificationsForTestAsync(CancellationToken.None);

        Assert.Equal(1, delivery.Calls);
        await using var verify = CreateDb(dbName);
        var n = await verify.Notifications.SingleAsync();
        Assert.True(n.Sent);
        Assert.NotNull(n.SentAt);
    }

    [Fact]
    public async Task HoldExpiry_BusinessHold_ReleasesBusinessCabinOnly()
    {
        var dbName = Guid.NewGuid().ToString("N");
        var day = DateTime.Today.AddDays(30);
        var businessHold = ExpiredHold(1, 1);
        businessHold.SeatClassId = FareCalculator.BusinessSeatClassId;
        await using var seed = CreateDb(dbName, City(1, "A"), City(2, "B"), Flight(1, 1, 2, day), businessHold);
        var flightBefore = await seed.Flights.FindAsync(1);

        await using var a = CreateDb(dbName);
        var svc = new ReservationBackgroundService(new StubScopeFactory(a), NullLogger<ReservationBackgroundService>.Instance);
        await svc.ProcessHoldExpiryForTestAsync(CancellationToken.None);

        await using var verify = CreateDb(dbName);
        var flight = (await verify.Flights.FindAsync(1))!;
        Assert.Equal(flightBefore!.BusinessSeats + 2, flight.BusinessSeats); // business released
        Assert.Equal(flightBefore.EconomySeats, flight.EconomySeats);        // economy untouched
        Assert.Equal(BookingStatus.Cancelled, (await verify.Bookings.SingleAsync()).BookingStatus);
    }

    [Fact]
    public async Task HoldExpiry_MultiLegItinerary_ReleasesEveryLeg()
    {
        var dbName = Guid.NewGuid().ToString("N");
        var day = DateTime.Today.AddDays(30);
        var leg1 = ExpiredHold(1, 1);
        var leg2 = ExpiredHold(2, 2);
        await using var seed = CreateDb(dbName, City(1, "A"), City(2, "B"), City(3, "C"),
            Flight(1, 1, 2, day), Flight(2, 2, 3, day), leg1, leg2);
        var f1 = (await seed.Flights.FindAsync(1))!.EconomySeats;
        var f2 = (await seed.Flights.FindAsync(2))!.EconomySeats;

        await using var a = CreateDb(dbName);
        var svc = new ReservationBackgroundService(new StubScopeFactory(a), NullLogger<ReservationBackgroundService>.Instance);
        await svc.ProcessHoldExpiryForTestAsync(CancellationToken.None);

        await using var verify = CreateDb(dbName);
        Assert.Equal(f1 + 2, (await verify.Flights.FindAsync(1))!.EconomySeats);
        Assert.Equal(f2 + 2, (await verify.Flights.FindAsync(2))!.EconomySeats);
    }

    [Fact]
    public async Task HoldExpiry_FailureDoesNotClaimHold_AndRetriesSuccessfully()
    {
        var dbName = Guid.NewGuid().ToString("N");
        var day = DateTime.Today.AddDays(30);
        // Booking references a flight that is missing: the pass cannot release inventory.
        await using var seed = CreateDb(dbName, ExpiredHold(1, 99));
        await using var first = CreateDb(dbName);
        var svc1 = new ReservationBackgroundService(new StubScopeFactory(first), NullLogger<ReservationBackgroundService>.Instance);
        await svc1.ProcessHoldExpiryForTestAsync(CancellationToken.None);

        await using (var verify = CreateDb(dbName))
        {
            var b = await verify.Bookings.SingleAsync();
            Assert.Null(b.HoldReleasedAt);                 // not claimed, so it is retried later
            Assert.Equal(BookingStatus.Active, b.BookingStatus);
        }

        // Repair the missing flight, then retry: the same hold is now released.
        await using (var repair = CreateDb(dbName))
        {
            repair.Flights.Add(Flight(99, 1, 2, day));
            await repair.SaveChangesAsync();
        }
        await using var second = CreateDb(dbName);
        var svc2 = new ReservationBackgroundService(new StubScopeFactory(second), NullLogger<ReservationBackgroundService>.Instance);
        await svc2.ProcessHoldExpiryForTestAsync(CancellationToken.None);

        await using var final = CreateDb(dbName);
        var booking = await final.Bookings.SingleAsync();
        Assert.NotNull(booking.HoldReleasedAt);
        Assert.Equal(BookingStatus.Cancelled, booking.BookingStatus);
    }

    [Fact]
    public async Task HoldExpiry_AlreadyReleased_IsSkipped()
    {
        var dbName = Guid.NewGuid().ToString("N");
        var day = DateTime.Today.AddDays(30);
        var released = ExpiredHold(1, 1);
        released.HoldReleasedAt = DateTime.UtcNow.AddHours(-1);
        released.BookingStatus = BookingStatus.Cancelled;
        await using var seed = CreateDb(dbName, City(1, "A"), City(2, "B"), Flight(1, 1, 2, day), released);
        var before = (await seed.Flights.FindAsync(1))!.EconomySeats;

        await using var a = CreateDb(dbName);
        var svc = new ReservationBackgroundService(new StubScopeFactory(a), NullLogger<ReservationBackgroundService>.Instance);
        await svc.ProcessHoldExpiryForTestAsync(CancellationToken.None);

        await using var verify = CreateDb(dbName);
        Assert.Equal(before, (await verify.Flights.FindAsync(1))!.EconomySeats); // no double release
    }

    [Fact]
    public async Task HoldExpiry_NonExpiredHold_IsUntouched()
    {
        var dbName = Guid.NewGuid().ToString("N");
        var day = DateTime.Today.AddDays(30);
        var fresh = ExpiredHold(1, 1);
        fresh.CreatedAt = DateTime.UtcNow.AddHours(-1); // inside 48h window
        await using var seed = CreateDb(dbName, City(1, "A"), City(2, "B"), Flight(1, 1, 2, day), fresh);

        await using var a = CreateDb(dbName);
        var svc = new ReservationBackgroundService(new StubScopeFactory(a), NullLogger<ReservationBackgroundService>.Instance);
        await svc.ProcessHoldExpiryForTestAsync(CancellationToken.None);

        await using var verify = CreateDb(dbName);
        var b = await verify.Bookings.SingleAsync();
        Assert.Null(b.HoldReleasedAt);
        Assert.Equal(BookingStatus.Active, b.BookingStatus);
    }

    [Fact]
    public async Task ConfirmedBooking_IsNeverExpired()
    {
        var dbName = Guid.NewGuid().ToString("N");
        var day = DateTime.Today.AddDays(30);
        var confirmed = new Booking
        {
            BookingId = 1,
            UserId = 1,
            FlightId = 1,
            BookingType = BookingType.Confirmed,
            BookingStatus = BookingStatus.Active,
            NumberOfAdults = 1,
            SeatClassId = 1,
            TotalPrice = 500m,
            DepartureDate = day,
            CreatedAt = DateTime.UtcNow.AddHours(-72)
        };
        await using var seed = CreateDb(dbName, City(1, "A"), City(2, "B"), Flight(1, 1, 2, day), confirmed);
        await using var a = CreateDb(dbName);
        var svc = new ReservationBackgroundService(new StubScopeFactory(a), NullLogger<ReservationBackgroundService>.Instance);
        await svc.ProcessHoldExpiryForTestAsync(CancellationToken.None);

        await using var verify = CreateDb(dbName);
        Assert.Equal(BookingStatus.Active, (await verify.Bookings.SingleAsync()).BookingStatus);
        Assert.Null((await verify.Bookings.SingleAsync()).HoldReleasedAt);
    }

    private sealed class StubScopeFactory(ApplicationDbContext db, INotificationDelivery? delivery = null) : IServiceScopeFactory
    {
        public IServiceScope CreateScope() => new StubScope(db, delivery);
    }

    private sealed class StubScope(ApplicationDbContext db, INotificationDelivery? delivery) : IServiceScope
    {
        public IServiceProvider ServiceProvider => new StubProvider(db, delivery);
        public void Dispose() { }
    }

    private sealed class StubProvider(ApplicationDbContext db, INotificationDelivery? delivery) : IServiceProvider
    {
        public object? GetService(Type t)
        {
            if (t == typeof(ApplicationDbContext)) return db;
            if (t == typeof(INotificationDelivery)) return delivery ?? new CountingDelivery();
            return null;
        }
    }
}