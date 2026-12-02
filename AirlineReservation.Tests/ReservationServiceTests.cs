using AirlineReservation.Data;
using AirlineReservation.Models;
using AirlineReservation.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace AirlineReservation.Tests;

public class ReservationServiceTests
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

    private static Flight Flight(DateTime departure) => new()
    {
        FlightId = 1, FlightNumber = "AR001", OriginCityId = 1, DestinationCityId = 2,
        DepartureDate = departure, DepartureTime = new TimeSpan(10, 0, 0), ArrivalTime = new TimeSpan(12, 0, 0),
        Duration = "2h 00m", EconomySeats = 100, BusinessSeats = 10, TicketPrice = 500m
    };

    private static Booking Booking(DateTime departure) => new()
    {
        BookingId = 1, UserId = 1, FlightId = 1, BookingType = BookingType.Confirmed,
        BookingStatus = BookingStatus.Active, NumberOfAdults = 1, TotalPrice = 500m,
        BookingDate = DateTime.UtcNow, DepartureDate = departure
    };

    [Fact]
    public async Task CreateAsync_BooksSelectedCabinAndPersistsBookingContext()
    {
        var departure = DateTime.Today.AddDays(30);
        await using var db = CreateDb(User(), Flight(departure));
        var service = CreateService(db);
        var request = new BookingRequest
        {
            FlightId = 1,
            NumberOfAdults = 2,
            SeatClassId = 2,
            TripType = TripType.RoundTrip,
            EmergencyContactName = "Ada Lovelace",
            EmergencyContactPhone = "+1 555 0100",
            IdempotencyKey = Guid.NewGuid().ToString("N"),
            Passengers =
            {
                new PassengerInput { FirstName = "Ada", LastName = "Lovelace" },
                new PassengerInput { FirstName = "Grace", LastName = "Hopper" }
            }
        };

        var result = await service.CreateAsync(1, request, block: false);

        Assert.True(result.Success);
        var booking = await db.Bookings.Include(x => x.Passengers).SingleAsync();
        Assert.Equal(2, booking.SeatClassId);
        Assert.Equal("Ada Lovelace", booking.EmergencyContactName);
        Assert.Equal("+1 555 0100", booking.EmergencyContactPhone);
        // Business fare (500) with the 21-day advance-purchase discount (10%) for two travelers.
        Assert.Equal(900m, booking.TotalPrice);
        Assert.Equal(8, (await db.Flights.SingleAsync()).BusinessSeats);
        Assert.Equal(100, (await db.Flights.SingleAsync()).EconomySeats);
    }

    [Fact]
    public async Task CancelAsync_RejectsCancellationAfterDeparture()
    {
        var departure = DateTime.Today.AddDays(-1);
        await using var db = CreateDb(User(), Flight(departure), Booking(departure),
            new CancellationRule { CancellationRuleId = 1, MinimumDaysBeforeDeparture = 0, RefundPercentage = 100 });
        var service = CreateService(db);

        var result = await service.CancelAsync(1, 1);

        Assert.False(result.Success);
        Assert.Equal(0m, result.Refund);
        Assert.Equal(BookingStatus.Active, (await db.Bookings.SingleAsync()).BookingStatus);
    }

    [Fact]
    public async Task CancelAsync_CapsRefundAtNetAmountCharged()
    {
        var departure = DateTime.Today.AddDays(30);
        await using var db = CreateDb(User(), Flight(departure), Booking(departure),
            new CancellationRule { CancellationRuleId = 1, MinimumDaysBeforeDeparture = 14, RefundPercentage = 100 },
            new Payment { PaymentId = 1, BookingId = 1, Amount = 200m, TransactionType = PaymentTransactionType.Charge,
                Status = PaymentStatus.Completed, CreditCardNumberMasked = "****1234", IdempotencyKey = "charge-test" });
        var service = CreateService(db);

        var result = await service.CancelAsync(1, 1);

        Assert.True(result.Success);
        Assert.Equal(200m, result.Refund);
        var refund = await db.Payments.SingleAsync(x => x.TransactionType == PaymentTransactionType.Refund);
        Assert.Equal(200m, refund.Amount);
        Assert.False(string.IsNullOrWhiteSpace(refund.GatewayTransactionId));
    }

    [Fact]
    public async Task CancelAsync_AccountsForPriorRefundsWhenBoundingRefund()
    {
        var departure = DateTime.Today.AddDays(30);
        await using var db = CreateDb(User(), Flight(departure), Booking(departure),
            new CancellationRule { CancellationRuleId = 1, MinimumDaysBeforeDeparture = 14, RefundPercentage = 100 },
            new Payment { PaymentId = 1, BookingId = 1, Amount = 500m, TransactionType = PaymentTransactionType.Charge,
                Status = PaymentStatus.Completed, CreditCardNumberMasked = "****1234", IdempotencyKey = "charge-test-2" },
            new Payment { PaymentId = 2, BookingId = 1, Amount = 450m, TransactionType = PaymentTransactionType.Refund,
                Status = PaymentStatus.Completed, CreditCardNumberMasked = "****", IdempotencyKey = "refund-test-prior" });
        var service = CreateService(db);

        var result = await service.CancelAsync(1, 1);

        Assert.True(result.Success);
        Assert.Equal(50m, result.Refund);
    }

    [Fact]
    public async Task CancelAsync_ReversesMilesInProportionToRefund()
    {
        var departure = DateTime.Today.AddDays(30);
        await using var db = CreateDb(User(), Flight(departure), Booking(departure),
            new CancellationRule { CancellationRuleId = 1, MinimumDaysBeforeDeparture = 14, RefundPercentage = 25 },
            new Payment { PaymentId = 1, BookingId = 1, Amount = 500m, TransactionType = PaymentTransactionType.Charge,
                Status = PaymentStatus.Completed, CreditCardNumberMasked = "****1234", IdempotencyKey = "charge-test-3" });
        var service = CreateService(db);

        var result = await service.CancelAsync(1, 1);

        Assert.True(result.Success);
        Assert.Equal(125m, result.Refund);
        Assert.Equal(875, (await db.Users.SingleAsync()).SkyMiles);
        Assert.Equal(-125, (await db.SkyMilesTransactions.SingleAsync()).MilesChange);
    }
}
