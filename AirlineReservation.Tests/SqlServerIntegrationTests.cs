using AirlineReservation.Data;
using AirlineReservation.Models;
using AirlineReservation.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AirlineReservation.Tests;

/// <summary>
/// Skips (reports Skipped, never Passed) when no SQL Server is configured.
/// Set SQLSERVER_TEST_CONNECTION to a SQL Server connection string to execute.
/// </summary>
public sealed class SqlServerFactAttribute : FactAttribute
{
    public SqlServerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SQLSERVER_TEST_CONNECTION")))
            Skip = "SQLSERVER_TEST_CONNECTION is not set; SQL Server integration tests were not executed.";
    }
}

/// <summary>
/// Creates an isolated, uniquely-named database on the configured SQL Server, applies the real
/// migrations, and deletes it afterwards. It never uses a production database name.
/// </summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    private string _connectionString = string.Empty;

    public bool Configured => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SQLSERVER_TEST_CONNECTION"));

    public async Task InitializeAsync()
    {
        if (!Configured) return;
        var builder = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("SQLSERVER_TEST_CONNECTION"))
        {
            InitialCatalog = $"SkyPulseTest_{Guid.NewGuid():N}",
            TrustServerCertificate = true
        };
        _connectionString = builder.ConnectionString;
        await using var db = CreateContext();
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        if (!Configured) return;
        await using var db = CreateContext();
        await db.Database.EnsureDeletedAsync();
    }

    public ApplicationDbContext CreateContext()
    {
        if (!Configured) throw new InvalidOperationException("SQL Server is not configured for this test run.");
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(_connectionString, o => o.EnableRetryOnFailure())
            .Options;
        return new ApplicationDbContext(options);
    }

    public string ConnectionString => _connectionString;
}

// Real SQL Server integration tests for migrations, constraints, concurrency and payment recovery.
// These are relational guarantees that EF InMemory cannot prove.
public class SqlServerIntegrationTests(SqlServerFixture fixture) : IClassFixture<SqlServerFixture>
{
    private static City City(int id, string name) => new() { CityId = id, CityName = name };
    private static Flight Flight(int id, string number, int origin, int destination, DateTime date, int eco = 100, int biz = 10) => new()
    {
        FlightId = id, FlightNumber = number, OriginCityId = origin, DestinationCityId = destination,
        DepartureDate = date, DepartureTime = new TimeSpan(10, 0, 0), ArrivalTime = new TimeSpan(12, 0, 0),
        Duration = "2h", EconomySeats = eco, BusinessSeats = biz, TicketPrice = 100m
    };
    private static Booking Hold(int id, int flightId, DateTime createdAt, int seats = 2, int seatClass = 1) => new()
    {
        BookingId = id, UserId = 1, FlightId = flightId, BookingType = BookingType.Blocked, BookingStatus = BookingStatus.Active,
        NumberOfAdults = seats, SeatClassId = seatClass, TotalPrice = 0m, DepartureDate = DateTime.Today.AddDays(30), CreatedAt = createdAt
    };
    private static User User(int id) => new() { UserId = id, Email = $"u{id}@example.com", FirstName = "U", LastName = "T", Role = UserRole.RegisteredUser };

    private static async Task SeedAsync(ApplicationDbContext db, params object[] entities)
    {
        db.AddRange(entities);
        await db.SaveChangesAsync();
    }

    private static ReservationService Service(ApplicationDbContext db, IPaymentGateway? gateway = null)
        => TestServices.Reservation(db, gateway);

    [SqlServerFact]
    public async Task Migrations_ApplyToFreshDatabase_AndNoMigrationsRemainPending()
    {
        await using var db = fixture.CreateContext();
        Assert.True(await db.Database.CanConnectAsync());
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.NotEmpty(await db.Database.GetAppliedMigrationsAsync());
    }

    [SqlServerFact]
    public async Task UniqueConstraints_AreEnforcedBySqlServer()
    {
        await using var db = fixture.CreateContext();
        var key = $"op:{Guid.NewGuid():N}";
        db.PaymentOperations.Add(new PaymentOperation { OperationKey = key, BookingId = 1, Amount = 10m, TransactionType = PaymentTransactionType.Charge });
        await db.SaveChangesAsync();
        db.PaymentOperations.Add(new PaymentOperation { OperationKey = key, BookingId = 1, Amount = 10m, TransactionType = PaymentTransactionType.Charge });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [SqlServerFact]
    public async Task ForeignKeys_And_DecimalPrecision_AreEnforced()
    {
        await using var db = fixture.CreateContext();
        db.Payments.Add(new Payment { BookingId = 987654, Amount = 12.34m, TransactionType = PaymentTransactionType.Charge, Status = PaymentStatus.Completed, CreditCardNumberMasked = "****", IdempotencyKey = Guid.NewGuid().ToString("N") });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        await using var db2 = fixture.CreateContext();
        db2.Cities.AddRange(City(1, "A"), City(2, "B"));
        db2.Users.Add(User(1));
        db2.Flights.Add(Flight(1, $"AR-{Guid.NewGuid():N}"[..12], 1, 2, DateTime.Today.AddDays(20)));
        await db2.SaveChangesAsync();
        db2.Bookings.Add(new Booking { BookingId = 1, UserId = 1, FlightId = 1, BookingType = BookingType.Confirmed, BookingStatus = BookingStatus.Active, NumberOfAdults = 1, SeatClassId = 1, TotalPrice = 123.456m, DepartureDate = DateTime.Today.AddDays(20), CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
        await db2.SaveChangesAsync();
        var stored = await db2.Bookings.AsNoTracking().SingleAsync(x => x.BookingId == 1);
        Assert.Equal(123.46m, stored.TotalPrice); // decimal(18,2)
    }

    [SqlServerFact]
    public async Task RowVersion_DetectsConcurrentInventoryUpdates()
    {
        await using var seed = fixture.CreateContext();
        seed.Cities.AddRange(City(1, "A"), City(2, "B"));
        seed.Flights.Add(Flight(1, $"AR-{Guid.NewGuid():N}"[..12], 1, 2, DateTime.Today.AddDays(20)));
        await seed.SaveChangesAsync();

        await using var a = fixture.CreateContext();
        await using var b = fixture.CreateContext();
        var fa = await a.Flights.SingleAsync();
        var fb = await b.Flights.SingleAsync();
        fa.EconomySeats -= 1;
        await a.SaveChangesAsync();
        fb.EconomySeats -= 1;
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => b.SaveChangesAsync());
    }

    [SqlServerFact]
    public async Task ConcurrentBookings_ForLastSeat_DoNotOversell()
    {
        await using var seed = fixture.CreateContext();
        seed.Cities.AddRange(City(1, "A"), City(2, "B"));
        seed.Users.Add(User(1));
        seed.Flights.Add(Flight(1, $"AR-{Guid.NewGuid():N}"[..12], 1, 2, DateTime.Today.AddDays(20), eco: 1, biz: 0));
        await seed.SaveChangesAsync();

        var request = new BookingRequest
        {
            FlightId = 1, NumberOfAdults = 1, SeatClassId = 1,
            Passengers = { new PassengerInput { FirstName = "A", LastName = "B", PassengerType = "Adult" } }
        };
        await using var c1 = fixture.CreateContext();
        await using var c2 = fixture.CreateContext();
        var results = await Task.WhenAll(Service(c1).CreateAsync(1, request, block: true), Service(c2).CreateAsync(1, request, block: true));
        Assert.Equal(1, results.Count(x => x.Success));

        await using var verify = fixture.CreateContext();
        Assert.Equal(0, (await verify.Flights.SingleAsync()).EconomySeats);
        Assert.Equal(1, await verify.Bookings.CountAsync());
    }

    [SqlServerFact]
    public async Task HoldExpiry_TwoWorkers_ReleaseSeatsExactlyOnce()
    {
        await using var seed = fixture.CreateContext();
        seed.Cities.AddRange(City(1, "A"), City(2, "B"));
        seed.Flights.Add(Flight(1, $"AR-{Guid.NewGuid():N}"[..12], 1, 2, DateTime.Today.AddDays(30), eco: 50, biz: 5));
        seed.Bookings.Add(Hold(1, 1, DateTime.UtcNow.AddHours(-72), seats: 2, seatClass: 2)); // business hold
        await seed.SaveChangesAsync();

        await using var c1 = fixture.CreateContext();
        await using var c2 = fixture.CreateContext();
        var w1 = new ReservationBackgroundService(new ScopeFactory(c1), NullLogger<ReservationBackgroundService>.Instance);
        var w2 = new ReservationBackgroundService(new ScopeFactory(c2), NullLogger<ReservationBackgroundService>.Instance);
        await Task.WhenAll(w1.ProcessHoldExpiryForTestAsync(default), w2.ProcessHoldExpiryForTestAsync(default));

        await using var verify = fixture.CreateContext();
        var flight = await verify.Flights.SingleAsync();
        Assert.Equal(5 + 2, flight.BusinessSeats); // released exactly once, in the booked cabin
        Assert.Equal(50, flight.EconomySeats);
        var booking = await verify.Bookings.SingleAsync();
        Assert.Equal(BookingStatus.Cancelled, booking.BookingStatus);
        Assert.NotNull(booking.HoldReleasedAt);
    }

    [SqlServerFact]
    public async Task PaymentOrchestrator_PostProviderDbFailure_PersistsReconciliationEvidence()
    {
        await using var seed = fixture.CreateContext();
        seed.Cities.AddRange(City(1, "A"), City(2, "B"));
        seed.Users.Add(User(1));
        seed.Flights.Add(Flight(1, $"AR-{Guid.NewGuid():N}"[..12], 1, 2, DateTime.Today.AddDays(20)));
        seed.Bookings.Add(new Booking { BookingId = 1, UserId = 1, FlightId = 1, BookingType = BookingType.Confirmed, BookingStatus = BookingStatus.Active, NumberOfAdults = 1, SeatClassId = 1, TotalPrice = 100m, DepartureDate = DateTime.Today.AddDays(20), CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
        await seed.SaveChangesAsync();

        await using var db = fixture.CreateContext();
        var gateway = new AlwaysOkGateway();
        var orchestrator = new PaymentOrchestrator(db, gateway, NullLogger<PaymentOrchestrator>.Instance);
        var key = $"buy:{Guid.NewGuid():N}";
        var result = await orchestrator.ExecuteAsync(
            new PaymentIntent(1, 100m, PaymentTransactionType.Charge, key),
            _ => throw new InvalidOperationException("forced local failure"));
        Assert.Equal(PaymentOrchestrationOutcome.Unknown, result.Outcome);

        await using var verify = fixture.CreateContext();
        var op = await verify.PaymentOperations.SingleAsync(x => x.OperationKey == key);
        Assert.Equal(PaymentOperationStatus.RequiresReconciliation, op.Status);
        Assert.NotNull(op.ProviderTransactionId);
        Assert.Equal(0, await verify.Payments.CountAsync(x => x.IdempotencyKey == key));

        // Retry never re-charges.
        var callsBefore = gateway.Calls;
        await using var retryDb = fixture.CreateContext();
        var retry = await new PaymentOrchestrator(retryDb, gateway, NullLogger<PaymentOrchestrator>.Instance)
            .ExecuteAsync(new PaymentIntent(1, 100m, PaymentTransactionType.Charge, key), _ => Task.CompletedTask);
        Assert.Equal(PaymentOrchestrationOutcome.Unknown, retry.Outcome);
        Assert.Equal(callsBefore, gateway.Calls);
    }

    private sealed class AlwaysOkGateway : IPaymentGateway
    {
        public int Calls;
        public Task<PaymentResult> ChargeAsync(PaymentRequest request, CancellationToken ct = default)
            => Task.FromResult(new PaymentResult(true, $"txn-{Interlocked.Increment(ref Calls)}", null));
        public Task<PaymentResult> RefundAsync(PaymentRequest request, CancellationToken ct = default)
            => Task.FromResult(new PaymentResult(true, $"txn-r-{Interlocked.Increment(ref Calls)}", null));
    }

    private sealed class ScopeFactory(ApplicationDbContext db) : IServiceScopeFactory
    {
        public IServiceScope CreateScope() => new Scope(db);
    }
    private sealed class Scope(ApplicationDbContext db) : IServiceScope
    {
        public IServiceProvider ServiceProvider => new Provider(db);
        public void Dispose() { }
    }
    private sealed class Provider(ApplicationDbContext db) : IServiceProvider
    {
        public object? GetService(Type t) => t == typeof(ApplicationDbContext) ? db : t == typeof(INotificationDelivery) ? new NoopDelivery() : null;
    }
    private sealed class NoopDelivery : INotificationDelivery
    {
        public Task<NotificationDeliveryResult> SendAsync(Notification n, CancellationToken ct = default) => Task.FromResult(new NotificationDeliveryResult(true, null));
    }
}
