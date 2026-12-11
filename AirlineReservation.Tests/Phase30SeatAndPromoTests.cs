using AirlineReservation.Data;
using AirlineReservation.Models;
using AirlineReservation.Services;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Tests;

/// <summary>Phase 30 — database-backed seat selection and promo-code redemption.</summary>
public class Phase30SeatAndPromoTests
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

    private static User User() => new()
    {
        UserId = 1,
        Email = "seats@example.com",
        Password = "TestPass123!",
        FirstName = "Seat",
        LastName = "Tester",
        SkyMiles = 0
    };

    private static Flight Flight(DateTime departure) => new()
    {
        FlightId = 1,
        FlightNumber = "AR901",
        OriginCityId = 1,
        DestinationCityId = 2,
        DepartureDate = departure,
        DepartureTime = new TimeSpan(10, 0, 0),
        ArrivalTime = new TimeSpan(12, 0, 0),
        Duration = "2h 00m",
        EconomySeats = 60,
        BusinessSeats = 8,
        TicketPrice = 500m
    };

    private static BookingRequest Request(params string[] seats) => new()
    {
        FlightId = 1,
        NumberOfAdults = 1,
        SeatClassId = 1,
        IdempotencyKey = Guid.NewGuid().ToString("N"),
        SeatNumbers = seats.ToList(),
        Passengers =
        {
            new PassengerInput { FirstName = "Ada", LastName = "Lovelace" }
        }
    };

    private static PromoCode Promo(string code, PromoDiscountType type, decimal value, DateTime? until = null, int? maxUses = null, int? maxPerUser = null) => new()
    {
        PromoCodeId = 1,
        Code = code,
        DiscountType = type,
        Value = value,
        ValidFrom = DateTime.UtcNow.AddDays(-1),
        ValidUntil = until ?? DateTime.UtcNow.AddDays(30),
        IsActive = true,
        MaxUses = maxUses,
        MaxUsesPerUser = maxPerUser
    };

    [Fact]
    public async Task CreateAsync_AssignsRequestedSeatsToPassengers()
    {
        var departure = DateTime.Today.AddDays(30);
        await using var db = CreateDb(User(), Flight(departure));
        var service = TestServices.Reservation(db);

        var result = await service.CreateAsync(1, Request("10A"), block: false);

        Assert.True(result.Success);
        var seat = await db.SeatAssignments.Include(x => x.Passenger).SingleAsync();
        Assert.Equal("10A", seat.SeatNumber);
        Assert.Equal(1, seat.SeatClassId);
        Assert.Equal("Ada", seat.Passenger.FirstName);
    }

    [Fact]
    public async Task CreateAsync_RejectsSeatAlreadyTaken()
    {
        var departure = DateTime.Today.AddDays(30);
        await using var db = CreateDb(User(), Flight(departure));
        var service = TestServices.Reservation(db);

        var first = await service.CreateAsync(1, Request("10A"), block: false);
        Assert.True(first.Success);

        var second = await service.CreateAsync(1, Request("10A"), block: false);

        Assert.False(second.Success);
        Assert.Contains("already taken", second.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, await db.SeatAssignments.CountAsync());
    }

    [Fact]
    public async Task CreateAsync_AutoAssignsSeatsWhenNoneRequested()
    {
        var departure = DateTime.Today.AddDays(30);
        await using var db = CreateDb(User(), Flight(departure));
        var service = TestServices.Reservation(db);

        var result = await service.CreateAsync(1, Request(), block: false);

        Assert.True(result.Success);
        var seat = await db.SeatAssignments.SingleAsync();
        Assert.Equal("10A", seat.SeatNumber); // first economy seat in the deterministic layout
    }

    [Fact]
    public async Task CancelAsync_QueuesCancellationEmail()
    {
        var departure = DateTime.Today.AddDays(30);
        await using var db = CreateDb(User(), Flight(departure));
        var service = TestServices.Reservation(db);
        var created = await service.CreateAsync(1, Request(), block: false);
        Assert.True(created.Success);

        Assert.True((await service.CancelAsync(1, created.Booking!.BookingId)).Success);

        var cancellation = await db.Notifications.SingleAsync(n => n.Type == NotificationType.Cancellation);
        Assert.Equal(created.Booking.BookingId, cancellation.BookingId);
    }

    [Fact]
    public async Task CancelAsync_ReleasesSeatAssignments()
    {
        var departure = DateTime.Today.AddDays(30);
        await using var db = CreateDb(User(), Flight(departure));
        var service = TestServices.Reservation(db);
        var created = await service.CreateAsync(1, Request("10A"), block: false);
        Assert.True(created.Success);

        var cancelled = await service.CancelAsync(1, created.Booking!.BookingId);

        Assert.True(cancelled.Success);
        Assert.Equal(0, await db.SeatAssignments.CountAsync());
    }

    [Fact]
    public async Task RoundTrip_Reschedule_MovesConcreteSeatAssignments()
    {
        var onward = DateTime.Today.AddDays(30);
        var back = onward.AddDays(7);
        var flights = new[]
        {
            RoundFlight(1, 1, 2, onward, new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0)),
            RoundFlight(2, 2, 1, back, new TimeSpan(16, 0, 0), new TimeSpan(18, 0, 0)),
            RoundFlight(3, 1, 2, onward.AddDays(1), new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0)),
            RoundFlight(4, 2, 1, back.AddDays(1), new TimeSpan(16, 0, 0), new TimeSpan(18, 0, 0)),
        };
        var seeds = new List<object> { User() };
        seeds.AddRange(flights);
        await using var db = CreateDb(seeds.ToArray());
        db.Add(new CancellationRule { CancellationRuleId = 1, MinimumDaysBeforeDeparture = 0, RefundPercentage = 100 });
        db.SaveChanges();
        var service = TestServices.Reservation(db);

        var created = await service.CreateAsync(1, new BookingRequest
        {
            FlightId = 1,
            ReturnFlightId = 2,
            NumberOfAdults = 1,
            SeatClassId = 1,
            TripType = TripType.RoundTrip,
            IdempotencyKey = Guid.NewGuid().ToString("N"),
            Passengers = { new PassengerInput { FirstName = "Ada", LastName = "Lovelace" } }
        }, block: false);
        Assert.True(created.Success);
        Assert.Equal(1, await db.SeatAssignments.CountAsync(x => x.FlightId == 1));
        Assert.Equal(1, await db.SeatAssignments.CountAsync(x => x.FlightId == 2));

        var rescheduled = await service.RescheduleAsync(1, created.Booking!.BookingId, newFlightId: 3, returnFlightId: 4);

        Assert.True(rescheduled.Success);
        Assert.Equal(0, await db.SeatAssignments.CountAsync(x => x.FlightId == 1 || x.FlightId == 2));
        Assert.Equal(1, await db.SeatAssignments.CountAsync(x => x.FlightId == 3));
        Assert.Equal(1, await db.SeatAssignments.CountAsync(x => x.FlightId == 4));
        Assert.Equal(2, await db.SeatAssignments.CountAsync());
    }

    private static Flight RoundFlight(int id, int origin, int dest, DateTime day, TimeSpan dep, TimeSpan arr) => new()
    {
        FlightId = id,
        FlightNumber = $"AR{id:000}",
        OriginCityId = origin,
        DestinationCityId = dest,
        DepartureDate = day,
        DepartureTime = dep,
        ArrivalTime = arr,
        Duration = "2h",
        EconomySeats = 60,
        BusinessSeats = 8,
        TicketPrice = 500m,
        FlightStatus = FlightStatus.Scheduled
    };

    [Fact]
    public async Task Reinstatement_ReReservesConcreteSeatsReleasedByCancellation()
    {
        var departure = DateTime.Today.AddDays(30);
        await using var db = CreateDb(User(), Flight(departure));
        var service = TestServices.Reservation(db);
        var created = await service.CreateAsync(1, Request("10A"), block: false);
        Assert.True(created.Success);
        var bookingId = created.Booking!.BookingId;
        Assert.True((await service.CancelAsync(1, bookingId)).Success);
        Assert.Equal(0, await db.SeatAssignments.CountAsync());

        var reinstated = await service.OverrideStatusAsync(bookingId, BookingStatus.Active, "tester");

        Assert.True(reinstated.Success);
        var seat = await db.SeatAssignments.SingleAsync();
        Assert.Equal("10A", seat.SeatNumber); // first seat freed by the cancellation
    }

    [Fact]
    public async Task PromoPercentage_ReducesFareAndRecordsRedemption()
    {
        var departure = DateTime.Today.AddDays(30);
        await using var db = CreateDb(User(), Flight(departure), Promo("SAVE10", PromoDiscountType.Percentage, 10m));
        var service = TestServices.Reservation(db);
        var request = Request();
        request.PromoCode = "SAVE10";

        var result = await service.CreateAsync(1, request, block: false);

        Assert.True(result.Success);
        var booking = await db.Bookings.SingleAsync();
        // Base 500 with 10% advance-purchase discount = 450; promo 10% = 45; total 405.
        Assert.Equal(450m, booking.TotalPrice + booking.DiscountAmount);
        Assert.Equal(45m, booking.DiscountAmount);
        Assert.Equal("SAVE10", booking.PromoCode);
        Assert.Equal(405m, booking.TotalPrice);
        var redemption = await db.PromoRedemptions.SingleAsync();
        Assert.Equal(45m, redemption.DiscountAmount);
        Assert.Equal(1, (await db.PromoCodes.SingleAsync()).UseCount);
    }

    [Fact]
    public async Task PromoFixed_IsCappedAtSubtotal()
    {
        var departure = DateTime.Today.AddDays(30);
        await using var db = CreateDb(User(), Flight(departure), Promo("BIG", PromoDiscountType.FixedAmount, 5000m));
        var service = TestServices.Reservation(db);
        var request = Request();
        request.PromoCode = "BIG";

        var result = await service.CreateAsync(1, request, block: false);

        Assert.True(result.Success);
        Assert.Equal(0m, (await db.Bookings.SingleAsync()).TotalPrice);
        Assert.Equal(450m, await db.PromoRedemptions.Select(x => x.DiscountAmount).SingleAsync());
    }

    [Fact]
    public async Task PromoExpired_IsRejected()
    {
        var departure = DateTime.Today.AddDays(30);
        await using var db = CreateDb(User(), Flight(departure), Promo("OLD", PromoDiscountType.Percentage, 10m, until: DateTime.UtcNow.AddDays(-1)));
        var service = TestServices.Reservation(db);
        var request = Request();
        request.PromoCode = "OLD";

        var result = await service.CreateAsync(1, request, block: false);

        Assert.False(result.Success);
        Assert.Contains("expired", result.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, await db.Bookings.CountAsync());
    }

    [Fact]
    public async Task PromoMaxUses_BlocksFurtherRedemption()
    {
        var departure = DateTime.Today.AddDays(30);
        await using var db = CreateDb(User(), Flight(departure), Promo("ONCE", PromoDiscountType.Percentage, 10m, maxUses: 1));
        var service = TestServices.Reservation(db);

        var first = Request();
        first.PromoCode = "ONCE";
        Assert.True((await service.CreateAsync(1, first, block: false)).Success);

        var second = Request();
        second.PromoCode = "ONCE";
        var result = await service.CreateAsync(1, second, block: false);

        Assert.False(result.Success);
        Assert.Contains("fully redeemed", result.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, await db.PromoRedemptions.CountAsync());
    }

    [Fact]
    public async Task PromoPerUserLimit_BlocksRepeatCustomer()
    {
        var departure = DateTime.Today.AddDays(30);
        await using var db = CreateDb(User(), Flight(departure), Promo("MINE", PromoDiscountType.Percentage, 10m, maxPerUser: 1));
        var service = TestServices.Reservation(db);

        var first = Request();
        first.PromoCode = "MINE";
        Assert.True((await service.CreateAsync(1, first, block: false)).Success);

        var second = Request();
        second.PromoCode = "MINE";
        var result = await service.CreateAsync(1, second, block: false);

        Assert.False(result.Success);
        Assert.Contains("maximum number of times", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task PromoRedeem_RechecksLimitsAfterValidation()
    {
        await using var db = CreateDb(User(), Promo("RACE", PromoDiscountType.Percentage, 10m, maxUses: 1, maxPerUser: 1));
        var promo = await db.PromoCodes.SingleAsync();
        var promoService = new PromoCodeService(db);
        var validation = await promoService.ValidateAsync("RACE", 1, 500m);
        Assert.True(validation.IsValid);

        promo.UseCount = 1;
        db.PromoRedemptions.Add(new PromoRedemption
        {
            PromoCodeId = promo.PromoCodeId,
            UserId = 1,
            DiscountAmount = 50m,
            RedeemedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        var result = await promoService.RedeemAsync(promo, 1, null, 50m);

        Assert.False(result.Success);
        Assert.Equal(1, await db.PromoRedemptions.CountAsync());
    }

    [Fact]
    public async Task PromoBelowMinimumSpend_IsRejected()
    {
        var departure = DateTime.Today.AddDays(30);
        var promo = Promo("MIN", PromoDiscountType.Percentage, 10m);
        promo.MinimumSpend = 1000m;
        await using var db = CreateDb(User(), Flight(departure), promo);
        var service = TestServices.Reservation(db);
        var request = Request();
        request.PromoCode = "MIN";

        var result = await service.CreateAsync(1, request, block: false);

        Assert.False(result.Success);
        Assert.Contains("minimum spend", result.Message, StringComparison.OrdinalIgnoreCase);
    }
}
