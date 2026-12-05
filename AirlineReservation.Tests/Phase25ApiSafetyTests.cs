#pragma warning disable CS1998, xUnit1031
using System.Security.Claims;
using AirlineReservation.Areas.Admin.Controllers;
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

internal sealed class FakeTempDataProvider : Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataProvider
{
    public IDictionary<string, object> LoadTempData(HttpContext context)
        => new Dictionary<string, object>();
    public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
}

// Phase 25 — admin API safe projections (no EF entity / navigation graph leakage)
// and admin-only payment reconciliation visibility.
public class Phase25ApiSafetyTests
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

    private static Flight Flight(int id, string number, int origin, int destination, DateTime date) => new()
    {
        FlightId = id, FlightNumber = number, OriginCityId = origin, DestinationCityId = destination,
        DepartureDate = date, DepartureTime = new TimeSpan(10, 0, 0), ArrivalTime = new TimeSpan(12, 0, 0),
        Duration = "2h 00m", EconomySeats = 100, BusinessSeats = 10, TicketPrice = 500m
    };

    private static AdminFlightController FlightController(ApplicationDbContext db)
    {
        var http = new DefaultHttpContext();
        http.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, "1"), new Claim(ClaimTypes.Role, "Admin")
        }, "test"));
        return new AdminFlightController(db) { ControllerContext = new ControllerContext { HttpContext = http } };
    }

    private static AdminBookingController BookingController(ApplicationDbContext db)
    {
        var http = new DefaultHttpContext();
        http.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, "1"), new Claim(ClaimTypes.Role, "Admin")
        }, "test"));
        var svc = new ReservationService(db, new SandboxPaymentGateway(NullLogger<SandboxPaymentGateway>.Instance));
        return new AdminBookingController(db, svc) { ControllerContext = new ControllerContext { HttpContext = http } };
    }

    // Admin flight list must be a projection, not raw entities with Schedules→Fares navigation.
    [Fact]
    public async Task AdminFlights_List_DoesNotLeakNavigationGraph()
    {
        var day = DateTime.Today.AddDays(30);
        await using var db = CreateDb(Guid.NewGuid().ToString("N"), City(1, "A"), City(2, "B"), Flight(1, "AR001", 1, 2, day));
        var result = await FlightController(db).List();
        var ok = Assert.IsType<OkObjectResult>(result);
        var json = System.Text.Json.JsonSerializer.Serialize(ok.Value);
        Assert.Contains("FlightId", json);
        Assert.DoesNotContain("Schedules", json);
        Assert.DoesNotContain("Fares", json);
        Assert.DoesNotContain("RowVersion", json);
    }

    // Admin booking list must not leak the Flight navigation or RowVersion.
    [Fact]
    public async Task AdminBookings_List_DoesNotLeakFlightNavigation()
    {
        var day = DateTime.Today.AddDays(30);
        var booking = new Booking
        {
            BookingId = 1, UserId = 1, FlightId = 1, BookingType = BookingType.Confirmed, BookingStatus = BookingStatus.Active,
            NumberOfAdults = 1, SeatClassId = 1, TotalPrice = 500m, DepartureDate = day
        };
        await using var db = CreateDb(Guid.NewGuid().ToString("N"), City(1, "A"), City(2, "B"), Flight(1, "AR001", 1, 2, day), booking);
        var result = await BookingController(db).List(null);
        var ok = Assert.IsType<OkObjectResult>(result);
        var json = System.Text.Json.JsonSerializer.Serialize(ok.Value);
        Assert.Contains("BookingId", json);
        Assert.DoesNotContain("\"Flight\"", json);
        Assert.DoesNotContain("RowVersion", json);
    }

    // Admin booking detail must not expose raw card data beyond the masked field.
    [Fact]
    public async Task AdminBookings_Get_MasksCardAndOmitsNavigation()
    {
        var day = DateTime.Today.AddDays(30);
        var booking = new Booking
        {
            BookingId = 1, UserId = 1, FlightId = 1, BookingType = BookingType.Confirmed, BookingStatus = BookingStatus.Active,
            NumberOfAdults = 1, SeatClassId = 1, TotalPrice = 500m, DepartureDate = day
        };
        var payment = new Payment
        {
            PaymentId = 1, BookingId = 1, Amount = 500m, CreditCardNumberMasked = "****",
            TransactionType = PaymentTransactionType.Charge, Status = PaymentStatus.Completed, IdempotencyKey = "charge:1:k1"
        };
        await using var db = CreateDb(Guid.NewGuid().ToString("N"), City(1, "A"), City(2, "B"), Flight(1, "AR001", 1, 2, day), booking, payment);
        var result = await BookingController(db).Get(1);
        var ok = Assert.IsType<OkObjectResult>(result);
        var json = System.Text.Json.JsonSerializer.Serialize(ok.Value);
        Assert.Contains("****", json);
        Assert.DoesNotContain("PasswordHash", json);
        Assert.DoesNotContain("RowVersion", json);
    }

    // Unreconciled payment operations are visible to admins and reconcilable idempotently.
    [Fact]
    public async Task AdminPaymentOperations_PendingAndReconcile()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        db.PaymentOperations.Add(new PaymentOperation
        {
            OperationKey = "charge:1:k9", CorrelationId = "c9", BookingId = 1,
            TransactionType = PaymentTransactionType.Charge, Amount = 100m,
            Status = PaymentOperationStatus.RequiresReconciliation
        });
        db.Payments.Add(new Payment
        {
            PaymentId = 1, BookingId = 1, Amount = 100m, CreditCardNumberMasked = "****",
            TransactionType = PaymentTransactionType.Charge, Status = PaymentStatus.Completed,
            IdempotencyKey = "charge:1:k9"
        });
        await db.SaveChangesAsync();
        var svc = new PaymentReconciliationService(db);
        var http = new DefaultHttpContext();
        http.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, "1"), new Claim(ClaimTypes.Role, "Admin")
        }, "test"));
        var controller = new AdminPaymentOperationController(svc) { ControllerContext = new ControllerContext { HttpContext = http } };

        var pending = Assert.IsType<OkObjectResult>(await controller.Pending());
        var pendingJson = System.Text.Json.JsonSerializer.Serialize(pending.Value);
        Assert.Contains("charge:1:k9", pendingJson);

        var reconciled = Assert.IsType<OkObjectResult>(await controller.Reconcile("charge:1:k9"));
        Assert.Contains("\"resolved\":true", System.Text.Json.JsonSerializer.Serialize(reconciled.Value));
        Assert.Equal(PaymentOperationStatus.Reconciled, (await db.PaymentOperations.SingleAsync()).Status);
    }
}

// Phase 25 — TicketOptions must apply the same overnight-aware / exact-return-date rules
// as the authoritative ReservationService, so the review screen never shows a journey
// the final service will reject.
public class Phase25TicketOptionsAlignmentTests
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

    private static User User() => new()
    {
        UserId = 1, Email = "test@example.com", Password = "TestPass123!", FirstName = "Test", LastName = "User", SkyMiles = 1000
    };

    private static City City(int id, string name) => new() { CityId = id, CityName = name };

    private static Flight Flight(int id, string number, int origin, int destination, DateTime date, TimeSpan dep, TimeSpan arr, decimal price = 500m) => new()
    {
        FlightId = id, FlightNumber = number, OriginCityId = origin, DestinationCityId = destination,
        DepartureDate = date, DepartureTime = dep, ArrivalTime = arr, Duration = "2h 00m",
        EconomySeats = 100, BusinessSeats = 10, TicketPrice = price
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
        controller.TempData = new Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionary(http, new FakeTempDataProvider());
        return controller;
    }

    private static BookingRequest RoundTrip(int onwardId, int returnId, DateTime? returnDate) => new()
    {
        FlightId = onwardId, ReturnFlightId = returnId, ReturnDate = returnDate,
        NumberOfAdults = 1, SeatClassId = 1, TripType = TripType.RoundTrip,
        IdempotencyKey = Guid.NewGuid().ToString("N"),
        Passengers = { new PassengerInput { FirstName = "Ada", LastName = "Lovelace" } }
    };

    // A return flight that departs before the overnight onward flight ARRIVES must be rejected
    // by TicketOptions (redirect to Create), matching ReservationService.
    [Fact]
    public async Task TicketOptions_RejectsReturnBeforeOvernightOnwardArrival()
    {
        var day = DateTime.Today.AddDays(30);
        // Onward departs 22:00 and arrives 02:00 the NEXT day (overnight).
        var onward = Flight(1, "AR001", 1, 2, day, new TimeSpan(22, 0, 0), new TimeSpan(2, 0, 0));
        // Return departs 23:00 the same calendar day as onward departure — before onward arrival.
        var ret = Flight(2, "AR002", 2, 1, day, new TimeSpan(23, 0, 0), new TimeSpan(3, 0, 0));
        await using var db = CreateDb(Guid.NewGuid().ToString("N"), User(), City(1, "A"), City(2, "B"), onward, ret);
        var controller = CreateController(db);
        controller.HttpContext.Session.SetString("BookingDraft",
            System.Text.Json.JsonSerializer.Serialize(RoundTrip(1, 2, day)));

        var result = await controller.TicketOptions();
        // Invalid return → redirect back to Create to re-pick, never render the review screen.
        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Create", redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    // A return flight on the wrong date must be rejected even if chronologically after arrival.
    [Fact]
    public async Task TicketOptions_RejectsReturnOnWrongDate()
    {
        var day = DateTime.Today.AddDays(30);
        var onward = Flight(1, "AR001", 1, 2, day, new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0));
        // Return is a week later, but the traveller asked for a different return date.
        var ret = Flight(2, "AR002", 2, 1, day.AddDays(7), new TimeSpan(16, 0, 0), new TimeSpan(18, 0, 0));
        await using var db = CreateDb(Guid.NewGuid().ToString("N"), User(), City(1, "A"), City(2, "B"), onward, ret);
        var controller = CreateController(db);
        controller.HttpContext.Session.SetString("BookingDraft",
            System.Text.Json.JsonSerializer.Serialize(RoundTrip(1, 2, day.AddDays(3))));

        var result = await controller.TicketOptions();
        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Create", redirect.ActionName);
    }

    // A valid round trip renders the review screen (View), not a redirect.
    [Fact]
    public async Task TicketOptions_AcceptsValidRoundTrip()
    {
        var day = DateTime.Today.AddDays(30);
        var onward = Flight(1, "AR001", 1, 2, day, new TimeSpan(10, 0, 0), new TimeSpan(12, 0, 0));
        var ret = Flight(2, "AR002", 2, 1, day.AddDays(7), new TimeSpan(16, 0, 0), new TimeSpan(18, 0, 0));
        await using var db = CreateDb(Guid.NewGuid().ToString("N"), User(), City(1, "A"), City(2, "B"), onward, ret);
        var controller = CreateController(db);
        controller.HttpContext.Session.SetString("BookingDraft",
            System.Text.Json.JsonSerializer.Serialize(RoundTrip(1, 2, day.AddDays(7))));

        var result = await controller.TicketOptions();
        Assert.IsType<ViewResult>(result);
    }
}