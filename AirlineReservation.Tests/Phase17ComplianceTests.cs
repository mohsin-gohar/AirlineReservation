using AirlineReservation.Controllers;
using AirlineReservation.Data;
using AirlineReservation.Models;
using AirlineReservation.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace AirlineReservation.Tests;

/// <summary>
/// Phase 17 Aptech compliance tests: round-trip refund correctness, SkyMiles proportionality,
/// search date-boundary / stopover-name / serviced-city / duplicate-city / overnight scenarios,
/// payment masking and passenger registration field persistence.
/// </summary>
public class Phase17ComplianceTests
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
        Duration = "2h 00m", EconomySeats = 100, BusinessSeats = 10, TicketPrice = 500m, FlightStatus = FlightStatus.Scheduled
    };

    private static Flight ReturnFlight(DateTime departure) => new()
    {
        FlightId = 2, FlightNumber = "AR002", OriginCityId = 2, DestinationCityId = 1,
        DepartureDate = departure, DepartureTime = new TimeSpan(16, 0, 0), ArrivalTime = new TimeSpan(18, 0, 0),
        Duration = "2h 00m", EconomySeats = 100, BusinessSeats = 10, TicketPrice = 400m, FlightStatus = FlightStatus.Scheduled
    };

    private static BookingRequest RoundTripRequest() => new()
    {
        FlightId = 1, ReturnFlightId = 2, NumberOfAdults = 1, SeatClassId = 1,
        TripType = TripType.RoundTrip, IdempotencyKey = Guid.NewGuid().ToString("N"),
        Passengers = { new PassengerInput { FirstName = "Ada", LastName = "Lovelace" } }
    };

    // ---- Round-trip refund correctness (no double count) ----

    [Fact]
    public async Task RoundTrip_PartialRefund_IsPercentageOfActualCharge_NotInflatedLegSum()
    {
        var onward = DateTime.Today.AddDays(30);
        var back = onward.AddDays(7);
        await using var db = CreateDb(User(), Flight(onward), ReturnFlight(back),
            new CancellationRule { CancellationRuleId = 1, MinimumDaysBeforeDeparture = 14, RefundPercentage = 50 });
        var service = CreateService(db);
        var created = await service.CreateAsync(1, RoundTripRequest(), block: false);
        Assert.True(created.Success);
        // Combined charge = (500 + 400) * 0.9 advance-purchase discount = 810.
        Assert.Equal(810m, created.Booking!.TotalPrice);

        var result = await service.CancelAsync(1, created.Booking.BookingId);

        Assert.True(result.Success);
        // 50% of the ACTUAL 810 charge = 405 (the old bug summed per-leg totals 810+360=1170 → 585).
        Assert.Equal(405m, result.Refund);
    }

    [Fact]
    public async Task RoundTrip_PartialRefund_ReversesMilesProportionalToRefund()
    {
        var onward = DateTime.Today.AddDays(30);
        var back = onward.AddDays(7);
        await using var db = CreateDb(User(), Flight(onward), ReturnFlight(back),
            new CancellationRule { CancellationRuleId = 1, MinimumDaysBeforeDeparture = 14, RefundPercentage = 50 });
        var service = CreateService(db);
        var created = await service.CreateAsync(1, RoundTripRequest(), block: false);
        Assert.True(created.Success);
        // Miles earned at purchase = (int)810 = 810 → balance 1000 + 810 = 1810.
        Assert.Equal(1810, (await db.Users.SingleAsync()).SkyMiles);

        await service.CancelAsync(1, created.Booking!.BookingId);

        // Reverse 50% of 810 = 405 miles → 1810 - 405 = 1405 (old bug reversed 585 → 1225).
        Assert.Equal(1405, (await db.Users.SingleAsync()).SkyMiles);
    }

    [Fact]
    public async Task RoundTrip_ZeroRefundPolicy_RefundsNothing()
    {
        var onward = DateTime.Today.AddDays(30);
        var back = onward.AddDays(7);
        await using var db = CreateDb(User(), Flight(onward), ReturnFlight(back),
            new CancellationRule { CancellationRuleId = 1, MinimumDaysBeforeDeparture = 0, RefundPercentage = 0 });
        var service = CreateService(db);
        var created = await service.CreateAsync(1, RoundTripRequest(), block: false);
        Assert.True(created.Success);

        var result = await service.CancelAsync(1, created.Booking!.BookingId);

        Assert.True(result.Success);
        Assert.Equal(0m, result.Refund);
        Assert.All(await db.Bookings.ToListAsync(), b => Assert.Equal(BookingStatus.Cancelled, b.BookingStatus));
    }

    // ---- Search algorithm defects ----

    private static Flight SearchFlight(int id, int origin, int dest, DateTime date, TimeSpan dep, TimeSpan arr, int eco = 100, int biz = 10, decimal price = 100m) => new()
    {
        FlightId = id, FlightNumber = $"AR{id:000}", OriginCityId = origin, DestinationCityId = dest,
        DepartureDate = date, DepartureTime = dep, ArrivalTime = arr, Duration = "1h 0m",
        EconomySeats = eco, BusinessSeats = biz, TicketPrice = price, FlightStatus = FlightStatus.Scheduled
    };

    [Fact]
    public async Task Search_SingleDate_DoesNotLeakNextDayFlights()
    {
        var day = DateTime.Today.AddDays(10);
        await using var db = CreateDb(
            SearchFlight(1, 1, 2, day, new TimeSpan(8, 0, 0), new TimeSpan(10, 0, 0)),
            SearchFlight(2, 1, 2, day.AddDays(1), new TimeSpan(9, 0, 0), new TimeSpan(11, 0, 0)));

        var results = await new FlightSearchService(db).SearchAsync(1, 2, day, null, 1, 1, 1, 0, 0);

        var itinerary = Assert.Single(results);
        Assert.Equal(1, itinerary.Legs[0].Flight.FlightId); // only the departure-day flight
    }

    [Fact]
    public async Task Search_RangeEndIsInclusive()
    {
        var day = DateTime.Today.AddDays(10);
        await using var db = CreateDb(
            SearchFlight(1, 1, 2, day, new TimeSpan(8, 0, 0), new TimeSpan(10, 0, 0)),
            SearchFlight(2, 1, 2, day.AddDays(2), new TimeSpan(9, 0, 0), new TimeSpan(11, 0, 0)));

        var results = await new FlightSearchService(db).SearchAsync(1, 2, day, day.AddDays(2), 1, 1, 1, 0, 0);

        Assert.Equal(2, results.Count); // both the start day and the inclusive end day
    }

    [Fact]
    public async Task Search_StopoverShowsCityNameNotId()
    {
        var day = DateTime.Today.AddDays(10);
        await using var db = CreateDb(
            new City { CityId = 1, CityName = "New York" },
            new City { CityId = 2, CityName = "Chicago" },
            new City { CityId = 4, CityName = "Miami" },
            SearchFlight(1, 1, 2, day, new TimeSpan(10, 0, 0), new TimeSpan(13, 0, 0)),
            SearchFlight(2, 2, 4, day, new TimeSpan(14, 0, 0), new TimeSpan(18, 0, 0)));

        var results = await new FlightSearchService(db).SearchAsync(1, 4, day, null, 1, 1, 1, 0, 0);

        var itinerary = Assert.Single(results);
        Assert.Equal(2, itinerary.Legs.Count);
        Assert.Equal("Chicago", itinerary.Legs[1].StopoverCity);
    }

    [Fact]
    public async Task Search_ServicedCitiesUseOnlyScheduledFutureFlights()
    {
        var today = DateTime.Today;
        await using var db = CreateDb(
            SearchFlight(1, 1, 2, today.AddDays(5), new TimeSpan(8, 0, 0), new TimeSpan(10, 0, 0)), // serviced
            new Flight { FlightId = 2, FlightNumber = "AR002", OriginCityId = 3, DestinationCityId = 4, DepartureDate = today.AddDays(5), DepartureTime = new TimeSpan(8, 0, 0), ArrivalTime = new TimeSpan(10, 0, 0), Duration = "2h", EconomySeats = 10, BusinessSeats = 2, TicketPrice = 100m, FlightStatus = FlightStatus.Cancelled }, // not serviced
            new Flight { FlightId = 3, FlightNumber = "AR003", OriginCityId = 5, DestinationCityId = 6, DepartureDate = today.AddDays(-3), DepartureTime = new TimeSpan(8, 0, 0), ArrivalTime = new TimeSpan(10, 0, 0), Duration = "2h", EconomySeats = 10, BusinessSeats = 2, TicketPrice = 100m, FlightStatus = FlightStatus.Scheduled }); // past

        var serviced = await new FlightSearchService(db).ServicedCityIdsAsync();

        Assert.Contains(1, serviced);
        Assert.Contains(2, serviced);
        Assert.DoesNotContain(3, serviced);
        Assert.DoesNotContain(4, serviced);
        Assert.DoesNotContain(5, serviced);
    }

    [Fact]
    public async Task Search_DuplicateCityNamesInDifferentRegionsAreAllowed()
    {
        await using var db = CreateDb(
            new City { CityId = 1, CityName = "Springfield", StateOrRegion = "Illinois" },
            new City { CityId = 2, CityName = "Springfield", StateOrRegion = "Massachusetts" });

        var matches = await db.Cities.Where(x => x.CityName == "Springfield").ToListAsync();

        Assert.Equal(2, matches.Count);
        Assert.Contains(matches, c => c.StateOrRegion == "Illinois");
        Assert.Contains(matches, c => c.StateOrRegion == "Massachusetts");
    }

    [Fact]
    public async Task Search_OvernightFlightFoundOnDepartureDate()
    {
        var day = DateTime.Today.AddDays(10);
        await using var db = CreateDb(
            SearchFlight(1, 1, 2, day, new TimeSpan(23, 30, 0), new TimeSpan(2, 0, 0)));

        var results = await new FlightSearchService(db).SearchAsync(1, 2, day, null, 1, 1, 1, 0, 0);

        var itinerary = Assert.Single(results);
        Assert.Equal(1, itinerary.Legs[0].Flight.FlightId);
    }

    // ---- Payment masking & registration ----

    [Fact]
    public void PaymentMask_KeepsOnlyLastFourDigits()
    {
        Assert.Equal("****1234", PaymentMask.Mask("4111 1111 1111 1234"));
        Assert.Equal("****", PaymentMask.Mask(null));
        Assert.Equal("****", PaymentMask.Mask("12"));
    }

    [Fact]
    public async Task Register_PersistsAllProfileFields_MasksPayment_StartsAtZeroMiles()
    {
        await using var db = CreateDb();
        var hasher = new PasswordHasher<User>();
        var controller = new AccountController(db, hasher);
        controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { Session = new FakeSession() } };
        var model = new RegisterViewModel
        {
            Email = "new@example.com", Password = "Secret123!", FirstName = "New", LastName = "Member",
            Address = "1 Sky Way", Phone = "+1 555 0199", Gender = "Female", Age = 30,
            PreferredPaymentMethod = "4111-1111-1111-9876"
        };

        var result = await controller.Register(model);

        Assert.IsType<RedirectToActionResult>(result);
        var user = await db.Users.SingleAsync();
        Assert.Equal("New", user.FirstName);
        Assert.Equal("Member", user.LastName);
        Assert.Equal("1 Sky Way", user.Address);
        Assert.Equal("+1 555 0199", user.PhoneNumber);
        Assert.Equal("Female", user.Gender);
        Assert.Equal(30, user.Age);
        Assert.Equal("****9876", user.PreferredCreditCard); // masked, never raw
        Assert.Equal(0, user.SkyMiles);
        Assert.False(string.IsNullOrEmpty(user.PasswordHash));
        Assert.NotEqual("Secret123!", user.PasswordHash);
    }

    // Minimal in-memory ISession so the controller's StartSession works without a server.
    private sealed class FakeSession : ISession
    {
        private readonly Dictionary<string, byte[]> _store = new();
        public string Id => "fake-session";
        public bool IsAvailable => true;
        public IEnumerable<string> Keys => _store.Keys;
        public void Clear() => _store.Clear();
        public Task CommitAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task LoadAsync(CancellationToken ct = default) => Task.CompletedTask;
        public void Remove(string key) => _store.Remove(key);
        public void Set(string key, byte[] value) => _store[key] = value;
        public bool TryGetValue(string key, out byte[] value) => _store.TryGetValue(key, out value!);
    }
}