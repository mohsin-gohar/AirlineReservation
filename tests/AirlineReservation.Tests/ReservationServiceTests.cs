using AirlineReservation.Data;
using AirlineReservation.Models;
using AirlineReservation.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace AirlineReservation.Tests;

public class ReservationServiceTests
{
    [Fact]
    public async Task Purchase_without_card_is_rejected_and_keeps_seats()
    {
        var (db, connection) = TestDb.Create();
        try
        {
            var service = new ReservationService(db);
            var result = await service.CreateAsync(1, Request(1, 1, card: null), block: false);

            Assert.False(result.Success);
            Assert.Contains("card", result.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(120, (await db.Flights.FindAsync(1))!.EconomySeats);
        }
        finally { await db.DisposeAsync(); connection.Dispose(); }
    }

    [Fact]
    public async Task Purchase_then_cancel_refunds_policy_amount_and_restores_seats()
    {
        var (db, connection) = TestDb.Create();
        try
        {
            var service = new ReservationService(db);
            var purchase = await service.CreateAsync(1, Request(1, 2, "4242424242424242"), block: false);
            Assert.True(purchase.Success, purchase.Message);
            Assert.Equal(118, (await db.Flights.FindAsync(1))!.EconomySeats);
            Assert.Equal(659.98m, purchase.Booking!.TotalPrice);

            var cancel = await service.CancelAsync(1, purchase.Booking.BookingId);
            Assert.True(cancel.Success, cancel.Message);
            // Departure is far in the future, so the seeded policy refunds 100%.
            Assert.Equal(659.98m, cancel.Refund);
            Assert.Equal(120, (await db.Flights.FindAsync(1))!.EconomySeats);
            Assert.Equal(BookingStatus.Cancelled, purchase.Booking.BookingStatus);
            Assert.NotNull(purchase.Booking.CancellationNumber);
            Assert.True(await db.Payments.AnyAsync(p => p.BookingId == purchase.Booking.BookingId && p.TransactionType == PaymentTransactionType.Refund));

            var secondCancel = await service.CancelAsync(1, purchase.Booking.BookingId);
            Assert.False(secondCancel.Success);
        }
        finally { await db.DisposeAsync(); connection.Dispose(); }
    }

    [Fact]
    public async Task Blocking_is_only_allowed_more_than_fourteen_days_before_departure()
    {
        var (db, connection) = TestDb.Create();
        try
        {
            var service = new ReservationService(db);
            var farOut = await service.CreateAsync(1, Request(1, 1, card: null), block: true);
            Assert.True(farOut.Success, farOut.Message);
            Assert.StartsWith("BLK-", farOut.Booking!.BlockingNumber);

            var soon = new Flight
            {
                FlightNumber = "AR900", OriginCityId = 1, DestinationCityId = 2,
                DepartureDate = DateTime.Today.AddDays(7), DepartureTime = new TimeSpan(9, 0, 0),
                ArrivalTime = new TimeSpan(11, 0, 0), Duration = "2h", EconomySeats = 10, TicketPrice = 100m
            };
            db.Flights.Add(soon);
            await db.SaveChangesAsync();

            var tooLate = await service.CreateAsync(1, Request(soon.FlightId, 1, card: null), block: true);
            Assert.False(tooLate.Success);
            Assert.Contains("two weeks", tooLate.Message);
        }
        finally { await db.DisposeAsync(); connection.Dispose(); }
    }

    [Fact]
    public async Task Purchase_is_rejected_when_seats_are_insufficient()
    {
        var (db, connection) = TestDb.Create();
        try
        {
            var flight = await db.Flights.FindAsync(1);
            flight!.EconomySeats = 1;
            await db.SaveChangesAsync();

            var service = new ReservationService(db);
            var result = await service.CreateAsync(1, Request(1, 2, "4242424242424242"), block: false);

            Assert.False(result.Success);
            Assert.Equal(1, (await db.Flights.FindAsync(1))!.EconomySeats);
        }
        finally { await db.DisposeAsync(); connection.Dispose(); }
    }

    [Fact]
    public async Task Admin_status_override_keeps_seat_inventory_consistent()
    {
        var (db, connection) = TestDb.Create();
        try
        {
            var service = new ReservationService(db);
            var purchase = await service.CreateAsync(1, Request(1, 1, "4242424242424242"), block: false);
            Assert.True(purchase.Success, purchase.Message);
            var id = purchase.Booking!.BookingId;

            Assert.True((await service.SetStatusAsync(id, BookingStatus.Cancelled)).Success);
            Assert.Equal(120, (await db.Flights.FindAsync(1))!.EconomySeats);

            Assert.True((await service.SetStatusAsync(id, BookingStatus.Active)).Success);
            Assert.Equal(119, (await db.Flights.FindAsync(1))!.EconomySeats);

            Assert.True((await service.SetStatusAsync(id, BookingStatus.Rescheduled)).Success);
            var reactivate = await service.SetStatusAsync(id, BookingStatus.Active);
            Assert.False(reactivate.Success);
        }
        finally { await db.DisposeAsync(); connection.Dispose(); }
    }

    [Fact]
    public async Task Reschedule_moves_passengers_seats_and_settles_fare_difference()
    {
        var (db, connection) = TestDb.Create();
        try
        {
            var alternative = new Flight
            {
                FlightNumber = "AR777", OriginCityId = 1, DestinationCityId = 2,
                DepartureDate = new DateTime(2030, 8, 5), DepartureTime = new TimeSpan(9, 0, 0),
                ArrivalTime = new TimeSpan(12, 0, 0), Duration = "3h", EconomySeats = 50, TicketPrice = 199m
            };
            db.Flights.Add(alternative);
            await db.SaveChangesAsync();

            var service = new ReservationService(db);
            var purchase = await service.CreateAsync(1, Request(1, 1, "4242424242424242"), block: false);
            Assert.True(purchase.Success, purchase.Message);
            var original = purchase.Booking!;

            var reschedule = await service.RescheduleAsync(1, original.BookingId, alternative.FlightId);
            Assert.True(reschedule.Success, reschedule.Message);

            Assert.Equal(BookingStatus.Rescheduled, original.BookingStatus);
            Assert.Equal(120, (await db.Flights.FindAsync(1))!.EconomySeats);
            Assert.Equal(49, (await db.Flights.FindAsync(alternative.FlightId))!.EconomySeats);
            Assert.Equal(199m, reschedule.Booking!.TotalPrice);
            Assert.True(await db.Payments.AnyAsync(p => p.BookingId == reschedule.Booking.BookingId
                && p.TransactionType == PaymentTransactionType.Refund && p.Amount == 130.99m));
            Assert.True(await db.Passengers.AnyAsync(p => p.BookingId == reschedule.Booking.BookingId));

            var again = await service.RescheduleAsync(1, original.BookingId, alternative.FlightId);
            Assert.False(again.Success);
        }
        finally { await db.DisposeAsync(); connection.Dispose(); }
    }

    private static BookingRequest Request(int flightId, int adults, string? card)
    {
        var request = new BookingRequest { FlightId = flightId, NumberOfAdults = adults, CreditCardNumber = card };
        request.Passengers = Enumerable.Range(0, adults)
            .Select(i => new PassengerInput { FirstName = $"Pax{i + 1}", LastName = "Test", PassengerType = "Adult" })
            .ToList();
        return request;
    }
}

internal static class TestDb
{
    public static (ApplicationDbContext Db, SqliteConnection Connection) Create()
    {
        var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        var db = new ApplicationDbContext(options);
        db.Database.EnsureCreated();
        return (db, connection);
    }
}
