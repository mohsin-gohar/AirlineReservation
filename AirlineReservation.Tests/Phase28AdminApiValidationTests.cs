using System.ComponentModel.DataAnnotations;
using AirlineReservation.Areas.Admin.Controllers;
using AirlineReservation.Data;
using AirlineReservation.DTOs;
using AirlineReservation.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Tests;

// Phase 28 - admin API validation and overposting protection.
public class Phase28AdminApiValidationTests
{
    private static ApplicationDbContext CreateDb(string name)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(name).Options;
        var db = new ApplicationDbContext(options);
        db.Cities.AddRange(new City { CityId = 1, CityName = "A" }, new City { CityId = 2, CityName = "B" });
        db.Flights.Add(new Flight { FlightId = 1, FlightNumber = "AR1", OriginCityId = 1, DestinationCityId = 2, DepartureDate = DateTime.Today.AddDays(20), DepartureTime = new TimeSpan(10, 0, 0), ArrivalTime = new TimeSpan(12, 0, 0), Duration = "2h", EconomySeats = 10, BusinessSeats = 2, TicketPrice = 100m });
        db.SaveChanges();
        return db;
    }

    private static T WithContext<T>(T controller) where T : ControllerBase
    {
        controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
        return controller;
    }

    [Theory]
    [InlineData(-1, null, 50, false)]   // negative days
    [InlineData(0, null, 101, false)]   // refund over 100
    [InlineData(0, null, -5, false)]    // negative refund
    [InlineData(0, null, 50, true)]     // valid
    [InlineData(7, 14, 75, true)]       // valid range
    public void CancellationRuleRequest_ValidatesAttributes(int min, int? max, decimal refund, bool valid)
    {
        var dto = new CancellationRuleRequest { MinimumDaysBeforeDeparture = min, MaximumDaysBeforeDeparture = max, RefundPercentage = refund };
        var results = new List<ValidationResult>();
        var ok = Validator.TryValidateObject(dto, new ValidationContext(dto), results, true);
        Assert.Equal(valid, ok);
    }

    [Fact]
    public async Task CancellationPolicyApi_RejectsMaximumBelowMinimum()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        var controller = WithContext(new AdminCancellationPolicyController(db));
        var result = await controller.Create(new CancellationRuleRequest { MinimumDaysBeforeDeparture = 10, MaximumDaysBeforeDeparture = 5, RefundPercentage = 50 });
        Assert.IsType<BadRequestObjectResult>(result);
        Assert.Equal(0, await db.CancellationRules.CountAsync());
    }

    [Fact]
    public async Task CancellationPolicyApi_CreatesValidRule_AndUpdatesExisting()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        var controller = WithContext(new AdminCancellationPolicyController(db));
        Assert.IsType<OkObjectResult>(await controller.Create(new CancellationRuleRequest { MinimumDaysBeforeDeparture = 7, MaximumDaysBeforeDeparture = 14, RefundPercentage = 75 }));
        var rule = await db.CancellationRules.SingleAsync();
        Assert.IsType<OkObjectResult>(await controller.Update(rule.CancellationRuleId, new CancellationRuleRequest { MinimumDaysBeforeDeparture = 10, MaximumDaysBeforeDeparture = 20, RefundPercentage = 50 }));
        rule = await db.CancellationRules.SingleAsync();
        Assert.Equal(10, rule.MinimumDaysBeforeDeparture);
        Assert.Equal(50, rule.RefundPercentage);
    }

    [Fact]
    public async Task CancellationPolicyApi_RejectsOverlappingDayRange()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        db.CancellationRules.Add(new CancellationRule { MinimumDaysBeforeDeparture = 0, MaximumDaysBeforeDeparture = 6, RefundPercentage = 25 });
        await db.SaveChangesAsync();
        var controller = WithContext(new AdminCancellationPolicyController(db));
        // 5-10 overlaps 0-6.
        var result = await controller.Create(new CancellationRuleRequest { MinimumDaysBeforeDeparture = 5, MaximumDaysBeforeDeparture = 10, RefundPercentage = 50 });
        Assert.IsType<ConflictObjectResult>(result);
        Assert.Equal(1, await db.CancellationRules.CountAsync());
    }

    [Fact]
    public async Task CancellationPolicyApi_OpenEndedRange_OverlapsLaterRange()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        db.CancellationRules.Add(new CancellationRule { MinimumDaysBeforeDeparture = 14, MaximumDaysBeforeDeparture = null, RefundPercentage = 100 });
        await db.SaveChangesAsync();
        var controller = WithContext(new AdminCancellationPolicyController(db));
        var result = await controller.Create(new CancellationRuleRequest { MinimumDaysBeforeDeparture = 20, MaximumDaysBeforeDeparture = 30, RefundPercentage = 50 });
        Assert.IsType<ConflictObjectResult>(result);
    }

    [Fact]
    public async Task CancellationPolicyMvc_RejectsOverlap()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        db.CancellationRules.Add(new CancellationRule { MinimumDaysBeforeDeparture = 0, MaximumDaysBeforeDeparture = 6, RefundPercentage = 25 });
        await db.SaveChangesAsync();
        var controller = new CancellationPolicyController(db);
        var result = await controller.Create(new CancellationRule { MinimumDaysBeforeDeparture = 5, MaximumDaysBeforeDeparture = 10, RefundPercentage = 50 });
        Assert.IsType<ViewResult>(result);
        Assert.False(controller.ModelState.IsValid);
        Assert.Equal(1, await db.CancellationRules.CountAsync());
    }

    [Fact]
    public async Task CancellationPolicyApi_UpdateUnknownId_ReturnsNotFound()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        var controller = WithContext(new AdminCancellationPolicyController(db));
        Assert.IsType<NotFoundResult>(await controller.Update(42, new CancellationRuleRequest { MinimumDaysBeforeDeparture = 0, RefundPercentage = 10 }));
    }

    [Fact]
    public async Task AdminFlightUpdate_UsesAllowListedDto_NoOverposting()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        var controller = WithContext(new AdminFlightController(db));
        var request = new FlightAdminRequest("AR-UPDATED", 2, 1, null, null, DateTime.Today.AddDays(25),
            new TimeSpan(9, 0, 0), new TimeSpan(11, 0, 0), "2h 00m", 7, 1, 250m, FlightStatus.Scheduled);
        var result = await controller.Update(1, request);
        Assert.IsType<OkObjectResult>(result);
        var flight = await db.Flights.SingleAsync();
        Assert.Equal("AR-UPDATED", flight.FlightNumber);
        Assert.Equal(2, flight.OriginCityId);
        Assert.Equal(250m, flight.TicketPrice);
        // The request DTO cannot carry a RowVersion or navigation graph.
        Assert.DoesNotContain(typeof(FlightAdminRequest).GetProperties(), p => p.Name is "RowVersion" or "OriginCity" or "Schedules" or "Bookings");
    }

    [Fact]
    public async Task AdminFlightSeats_RejectsNegativeInventory()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        var controller = WithContext(new AdminFlightController(db));
        var result = await controller.Seats(1, new SeatAdjustmentRequest(-1, 0));
        Assert.IsType<BadRequestObjectResult>(result);
        Assert.Equal(10, (await db.Flights.SingleAsync()).EconomySeats);
    }
}
