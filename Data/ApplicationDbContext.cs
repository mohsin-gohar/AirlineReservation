using AirlineReservation.Models;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Data;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<City> Cities => Set<City>();
    public DbSet<Flight> Flights => Set<Flight>();
    public DbSet<Booking> Bookings => Set<Booking>();
    public DbSet<Passenger> Passengers => Set<Passenger>();
    public DbSet<CancellationRule> CancellationRules => Set<CancellationRule>();
    public DbSet<Airport> Airports => Set<Airport>();
    public DbSet<FlightSchedule> FlightSchedules => Set<FlightSchedule>();
    public DbSet<SeatClass> SeatClasses => Set<SeatClass>();
    public DbSet<FlightFare> FlightFares => Set<FlightFare>();
    public DbSet<AirlineReservation.Models.Route> Routes => Set<AirlineReservation.Models.Route>();
    public DbSet<Itinerary> Itineraries => Set<Itinerary>();
    public DbSet<ItineraryLeg> ItineraryLegs => Set<ItineraryLeg>();
    public DbSet<LifecycleOperation> LifecycleOperations => Set<LifecycleOperation>();
    public DbSet<PaymentOperation> PaymentOperations => Set<PaymentOperation>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<SkyMilesTransaction> SkyMilesTransactions => Set<SkyMilesTransaction>();
    public DbSet<NewsletterSubscription> NewsletterSubscriptions => Set<NewsletterSubscription>();
    public DbSet<SeatAssignment> SeatAssignments => Set<SeatAssignment>();
    public DbSet<PromoCode> PromoCodes => Set<PromoCode>();
    public DbSet<PromoRedemption> PromoRedemptions => Set<PromoRedemption>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>().HasIndex(x => x.Email).IsUnique();
        // City names are NOT globally unique: the same name can exist in different states/regions
        // (e.g. "Springfield"). Identity is the CityId; a non-unique index keeps lookups fast while
        // ambiguity is resolved by the search UI (state/region + id selection).
        modelBuilder.Entity<City>().HasIndex(x => x.CityName);
        modelBuilder.Entity<Flight>().HasIndex(x => x.FlightNumber).IsUnique();
        modelBuilder.Entity<Booking>().HasIndex(x => x.BlockingNumber).IsUnique().HasFilter("[BlockingNumber] IS NOT NULL");
        modelBuilder.Entity<Booking>().HasIndex(x => x.ConfirmationNumber).IsUnique().HasFilter("[ConfirmationNumber] IS NOT NULL");
        modelBuilder.Entity<Flight>().Property(x => x.TicketPrice).HasPrecision(18, 2);
        modelBuilder.Entity<Booking>().Property(x => x.TotalPrice).HasPrecision(18, 2);

        modelBuilder.Entity<Flight>().HasOne(x => x.OriginCity).WithMany(x => x.OriginFlights).HasForeignKey(x => x.OriginCityId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Flight>().HasOne(x => x.DestinationCity).WithMany(x => x.DestinationFlights).HasForeignKey(x => x.DestinationCityId).OnDelete(DeleteBehavior.Restrict);
        // Phase 6 — optimistic concurrency on the seat counter so parallel bookings cannot oversell.
        modelBuilder.Entity<Flight>().Property(x => x.RowVersion).IsRowVersion();
        modelBuilder.Entity<Booking>().HasOne(x => x.User).WithMany(x => x.Bookings).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Booking>().HasOne(x => x.Flight).WithMany(x => x.Bookings).HasForeignKey(x => x.FlightId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Passenger>().HasOne(x => x.Booking).WithMany(x => x.Passengers).HasForeignKey(x => x.BookingId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<City>().HasOne(x => x.NearestServicedCity).WithMany(x => x.NearbyCities).HasForeignKey(x => x.NearestServicedCityId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Airport>().HasIndex(x => x.Code).IsUnique();
        modelBuilder.Entity<Airport>().HasOne(x => x.City).WithMany(x => x.Airports).HasForeignKey(x => x.CityId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Flight>().HasOne(x => x.OriginAirport).WithMany(x => x.OriginFlights).HasForeignKey(x => x.OriginAirportId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Flight>().HasOne(x => x.DestinationAirport).WithMany(x => x.DestinationFlights).HasForeignKey(x => x.DestinationAirportId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<FlightSchedule>().HasOne(x => x.Flight).WithMany(x => x.Schedules).HasForeignKey(x => x.FlightId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<FlightFare>().HasOne(x => x.FlightSchedule).WithMany(x => x.Fares).HasForeignKey(x => x.FlightScheduleId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<FlightFare>().HasOne(x => x.SeatClass).WithMany(x => x.Fares).HasForeignKey(x => x.SeatClassId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Itinerary>().HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<Booking>().HasOne(x => x.Itinerary).WithMany(x => x.Bookings).HasForeignKey(x => x.ItineraryId).OnDelete(DeleteBehavior.SetNull);
        // Normalized itinerary legs: a journey owns ordered legs; a leg references its flight.
        modelBuilder.Entity<ItineraryLeg>().HasOne(x => x.Itinerary).WithMany(x => x.Legs).HasForeignKey(x => x.ItineraryId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<ItineraryLeg>().HasOne(x => x.Flight).WithMany().HasForeignKey(x => x.FlightId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<ItineraryLeg>().HasIndex(x => new { x.ItineraryId, x.Sequence });
        // Durable lifecycle operation identity: unique operation key, and (booking, type) lookup.
        modelBuilder.Entity<LifecycleOperation>()
            .HasOne(x => x.ReversesOperation)
            .WithMany()
            .HasForeignKey(x => x.ReversesOperationId)
            .OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<LifecycleOperation>()
            .HasIndex(x => x.OperationKey).IsUnique();
        modelBuilder.Entity<LifecycleOperation>()
            .HasIndex(x => new { x.BookingId, x.OperationType });
        // Durable external-payment operation records: unique operation key for idempotency,
        // correlation id for tracing, index on (BookingId, Status) for reconciliation lookups.
        modelBuilder.Entity<PaymentOperation>()
            .HasIndex(x => x.OperationKey).IsUnique();
        modelBuilder.Entity<PaymentOperation>()
            .HasIndex(x => x.CorrelationId);
        modelBuilder.Entity<PaymentOperation>()
            .HasIndex(x => new { x.BookingId, x.Status });
        modelBuilder.Entity<PaymentOperation>().Property(x => x.Amount).HasPrecision(18, 2);
        modelBuilder.Entity<Payment>().HasOne(x => x.Booking).WithMany(x => x.Payments).HasForeignKey(x => x.BookingId).OnDelete(DeleteBehavior.Cascade);
        // Phase 7 — durable idempotency: a key can only ever be recorded once, even across processes.
        modelBuilder.Entity<Payment>().HasIndex(x => x.IdempotencyKey).IsUnique().HasFilter("[IdempotencyKey] IS NOT NULL");
        modelBuilder.Entity<Notification>().HasOne(x => x.User).WithMany(x => x.Notifications).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Notification>().HasOne(x => x.Booking).WithMany(x => x.Notifications).HasForeignKey(x => x.BookingId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<SkyMilesTransaction>().HasOne(x => x.User).WithMany(x => x.SkyMilesTransactions).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<Payment>().Property(x => x.Amount).HasPrecision(18, 2);
        modelBuilder.Entity<FlightFare>().Property(x => x.BasePrice).HasPrecision(18, 2);
        modelBuilder.Entity<FlightFare>().Property(x => x.CurrentPrice).HasPrecision(18, 2);

        modelBuilder.Entity<CancellationRule>().Property(x => x.RefundPercentage).HasPrecision(5, 2);
        modelBuilder.Entity<City>().Property(x => x.DistanceToNearestServicedCity).HasPrecision(18, 2);
        modelBuilder.Entity<AirlineReservation.Models.Route>().Property(x => x.OriginCityId).IsRequired();
        modelBuilder.Entity<AirlineReservation.Models.Route>().Property(x => x.DestinationCityId).IsRequired();
        modelBuilder.Entity<AirlineReservation.Models.Route>().Property(x => x.IntermediateStops).HasMaxLength(500);
        modelBuilder.Entity<AirlineReservation.Models.Route>().Property(x => x.FlightIds).HasMaxLength(500);
        modelBuilder.Entity<AirlineReservation.Models.Route>().Property(x => x.TotalDuration).HasMaxLength(50);
        modelBuilder.Entity<AirlineReservation.Models.Route>().HasIndex(x => new { x.OriginCityId, x.DestinationCityId }).IsUnique();
        modelBuilder.Entity<AirlineReservation.Models.Route>().HasOne<City>().WithMany().HasForeignKey(x => x.OriginCityId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<AirlineReservation.Models.Route>().HasOne<City>().WithMany().HasForeignKey(x => x.DestinationCityId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Booking>().Property(x => x.DepartureDate).IsRequired();
        modelBuilder.Entity<Booking>().HasIndex(x => x.UserId);
        modelBuilder.Entity<Booking>().HasIndex(x => x.FlightId);
        modelBuilder.Entity<Passenger>().Property(x => x.PassengerType).HasMaxLength(30);

        modelBuilder.Entity<NewsletterSubscription>().HasIndex(x => x.Email).IsUnique();
        modelBuilder.Entity<NewsletterSubscription>().HasKey(x => x.SubscriptionId);
        modelBuilder.Entity<NewsletterSubscription>().Property(x => x.SubscribedAt).IsRequired();

        // Seat selection: one seat per passenger, and one passenger can never hold two seats.
        modelBuilder.Entity<SeatAssignment>().HasIndex(x => new { x.FlightId, x.SeatNumber }).IsUnique();
        modelBuilder.Entity<SeatAssignment>()
            .HasOne(x => x.Flight).WithMany().HasForeignKey(x => x.FlightId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<SeatAssignment>()
            .HasOne(x => x.Passenger).WithOne(x => x.Seat).HasForeignKey<SeatAssignment>(x => x.PassengerId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<SeatAssignment>().Property(x => x.SeatNumber).HasMaxLength(5);

        // Promo codes: code unique, monetary precision, and one redemption per booking.
        modelBuilder.Entity<PromoCode>().HasIndex(x => x.Code).IsUnique();
        modelBuilder.Entity<PromoCode>().Property(x => x.Value).HasPrecision(18, 2);
        modelBuilder.Entity<PromoCode>().Property(x => x.MinimumSpend).HasPrecision(18, 2);
        modelBuilder.Entity<PromoRedemption>()
            .HasIndex(x => new { x.PromoCodeId, x.BookingId }).IsUnique().HasFilter("[BookingId] IS NOT NULL");
        modelBuilder.Entity<PromoRedemption>().Property(x => x.DiscountAmount).HasPrecision(18, 2);
        modelBuilder.Entity<PromoRedemption>()
            .HasOne(x => x.PromoCode).WithMany(x => x.Redemptions).HasForeignKey(x => x.PromoCodeId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<PromoRedemption>()
            .HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<PromoRedemption>()
            .HasOne(x => x.Booking).WithMany().HasForeignKey(x => x.BookingId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<Booking>().Property(x => x.DiscountAmount).HasPrecision(18, 2);

        modelBuilder.Entity<City>().HasData(
            new City { CityId = 1, CityName = "New York", StateOrRegion = "New York", Country = "USA" },
            new City { CityId = 2, CityName = "Los Angeles", StateOrRegion = "California", Country = "USA" },
            new City { CityId = 3, CityName = "Chicago", StateOrRegion = "Illinois", Country = "USA" },
            new City { CityId = 4, CityName = "Miami", StateOrRegion = "Florida", Country = "USA" },
            new City { CityId = 5, CityName = "Springfield", StateOrRegion = "Illinois", Country = "USA" },
            new City { CityId = 6, CityName = "Springfield", StateOrRegion = "Massachusetts", Country = "USA" },
            new City { CityId = 7, CityName = "Lahore", StateOrRegion = "Punjab", Country = "Pakistan", NearestServicedCityId = 1, DistanceToNearestServicedCity = 320m },
            new City { CityId = 8, CityName = "London", StateOrRegion = "England", Country = "UK" },
            new City { CityId = 9, CityName = "Paris", StateOrRegion = "Ile-de-France", Country = "France" },
            new City { CityId = 10, CityName = "Toronto", StateOrRegion = "Ontario", Country = "Canada" },
            new City { CityId = 11, CityName = "Vancouver", StateOrRegion = "British Columbia", Country = "Canada" },
            new City { CityId = 12, CityName = "Dubai", StateOrRegion = "Dubai", Country = "UAE" },
            new City { CityId = 13, CityName = "Abu Dhabi", StateOrRegion = "Abu Dhabi", Country = "UAE" },
            new City { CityId = 14, CityName = "Riyadh", StateOrRegion = "Riyadh", Country = "Saudi Arabia" },
            new City { CityId = 15, CityName = "Islamabad", StateOrRegion = "Islamabad", Country = "Pakistan" },
            new City { CityId = 16, CityName = "Sydney", StateOrRegion = "New South Wales", Country = "Australia" },
            new City { CityId = 17, CityName = "Berlin", StateOrRegion = "Berlin", Country = "Germany" },
            new City { CityId = 18, CityName = "Madrid", StateOrRegion = "Madrid", Country = "Spain" },
            new City { CityId = 19, CityName = "Amsterdam", StateOrRegion = "North Holland", Country = "Netherlands" },
            new City { CityId = 20, CityName = "Geneva", StateOrRegion = "Geneva", Country = "Switzerland" });
        modelBuilder.Entity<Airport>().HasData(
            new Airport { AirportId = 1, Code = "JFK", Name = "John F. Kennedy International", CityId = 1 },
            new Airport { AirportId = 2, Code = "LAX", Name = "Los Angeles International", CityId = 2 },
            new Airport { AirportId = 3, Code = "ORD", Name = "O'Hare International", CityId = 3 },
            new Airport { AirportId = 4, Code = "MIA", Name = "Miami International", CityId = 4 },
            new Airport { AirportId = 5, Code = "LHR", Name = "London Heathrow", CityId = 8 },
            new Airport { AirportId = 6, Code = "CDG", Name = "Paris Charles de Gaulle", CityId = 9 },
            new Airport { AirportId = 7, Code = "YYZ", Name = "Toronto Pearson", CityId = 10 },
            new Airport { AirportId = 8, Code = "YVR", Name = "Vancouver", CityId = 11 },
            new Airport { AirportId = 9, Code = "DXB", Name = "Dubai International", CityId = 12 },
            new Airport { AirportId = 10, Code = "AUH", Name = "Abu Dhabi International", CityId = 13 },
            new Airport { AirportId = 11, Code = "RUH", Name = "Riyadh International", CityId = 14 },
            new Airport { AirportId = 12, Code = "ISB", Name = "Islamabad", CityId = 15 },
            new Airport { AirportId = 13, Code = "SYD", Name = "Sydney", CityId = 16 },
            new Airport { AirportId = 14, Code = "BER", Name = "Berlin Brandenburg", CityId = 17 },
            new Airport { AirportId = 15, Code = "MAD", Name = "Madrid Adolfo Suarez", CityId = 18 },
            new Airport { AirportId = 16, Code = "AMS", Name = "Amsterdam Schiphol", CityId = 19 });
        modelBuilder.Entity<Flight>().HasData(
            new Flight { FlightId = 1, FlightNumber = "AR101", OriginCityId = 1, DestinationCityId = 2, OriginAirportId = 1, DestinationAirportId = 2, DepartureDate = new DateTime(2030, 6, 15), DepartureTime = new TimeSpan(8, 0, 0), ArrivalTime = new TimeSpan(11, 15, 0), Duration = "3h 15m", EconomySeats = 120, BusinessSeats = 20, TicketPrice = 329.99m, FlightStatus = FlightStatus.Scheduled },
            new Flight { FlightId = 2, FlightNumber = "AR202", OriginCityId = 2, DestinationCityId = 4, OriginAirportId = 2, DestinationAirportId = 4, DepartureDate = new DateTime(2030, 7, 20), DepartureTime = new TimeSpan(9, 30, 0), ArrivalTime = new TimeSpan(17, 0, 0), Duration = "7h 30m", EconomySeats = 150, BusinessSeats = 16, TicketPrice = 279.99m, FlightStatus = FlightStatus.Scheduled },
            new Flight { FlightId = 3, FlightNumber = "AR303", OriginCityId = 1, DestinationCityId = 3, OriginAirportId = 1, DestinationAirportId = 3, DepartureDate = new DateTime(2026, 9, 25), DepartureTime = new TimeSpan(7, 30, 0), ArrivalTime = new TimeSpan(9, 5, 0), Duration = "1h 35m", EconomySeats = 140, BusinessSeats = 12, TicketPrice = 189.50m, FlightStatus = FlightStatus.Scheduled },
            new Flight { FlightId = 4, FlightNumber = "AR404", OriginCityId = 3, DestinationCityId = 1, OriginAirportId = 3, DestinationAirportId = 1, DepartureDate = new DateTime(2026, 9, 26), DepartureTime = new TimeSpan(18, 0, 0), ArrivalTime = new TimeSpan(19, 40, 0), Duration = "1h 40m", EconomySeats = 140, BusinessSeats = 12, TicketPrice = 179.00m, FlightStatus = FlightStatus.Scheduled },
            new Flight { FlightId = 5, FlightNumber = "AR505", OriginCityId = 4, DestinationCityId = 1, OriginAirportId = 4, DestinationAirportId = 1, DepartureDate = new DateTime(2026, 10, 2), DepartureTime = new TimeSpan(6, 45, 0), ArrivalTime = new TimeSpan(9, 45, 0), Duration = "3h 00m", EconomySeats = 160, BusinessSeats = 18, TicketPrice = 215.75m, FlightStatus = FlightStatus.Scheduled },
            new Flight { FlightId = 6, FlightNumber = "AR606", OriginCityId = 1, DestinationCityId = 4, OriginAirportId = 1, DestinationAirportId = 4, DepartureDate = new DateTime(2026, 10, 5), DepartureTime = new TimeSpan(10, 15, 0), ArrivalTime = new TimeSpan(13, 30, 0), Duration = "3h 15m", EconomySeats = 160, BusinessSeats = 18, TicketPrice = 229.99m, FlightStatus = FlightStatus.Scheduled },
            new Flight { FlightId = 7, FlightNumber = "AR707", OriginCityId = 1, DestinationCityId = 2, OriginAirportId = 1, DestinationAirportId = 2, DepartureDate = new DateTime(2026, 10, 8), DepartureTime = new TimeSpan(23, 30, 0), ArrivalTime = new TimeSpan(2, 0, 0), Duration = "2h 30m", EconomySeats = 140, BusinessSeats = 14, TicketPrice = 349.99m, FlightStatus = FlightStatus.Scheduled },
            new Flight { FlightId = 8, FlightNumber = "AR800", OriginCityId = 1, DestinationCityId = 8, OriginAirportId = 1, DestinationAirportId = 5, DepartureDate = new DateTime(2026, 11, 1), DepartureTime = new TimeSpan(6, 0, 0), ArrivalTime = new TimeSpan(9, 45, 0), Duration = "3h 45m", EconomySeats = 130, BusinessSeats = 16, TicketPrice = 450.00m, FlightStatus = FlightStatus.Scheduled },
            new Flight { FlightId = 9, FlightNumber = "AR801", OriginCityId = 8, DestinationCityId = 1, OriginAirportId = 5, DestinationAirportId = 1, DepartureDate = new DateTime(2026, 11, 2), DepartureTime = new TimeSpan(14, 0, 0), ArrivalTime = new TimeSpan(18, 30, 0), Duration = "4h 30m", EconomySeats = 120, BusinessSeats = 14, TicketPrice = 420.00m, FlightStatus = FlightStatus.Scheduled },
            new Flight { FlightId = 10, FlightNumber = "AR802", OriginCityId = 10, DestinationCityId = 11, OriginAirportId = 7, DestinationAirportId = 8, DepartureDate = new DateTime(2026, 11, 3), DepartureTime = new TimeSpan(8, 0, 0), ArrivalTime = new TimeSpan(11, 30, 0), Duration = "3h 30m", EconomySeats = 110, BusinessSeats = 12, TicketPrice = 260.00m, FlightStatus = FlightStatus.Scheduled },
            new Flight { FlightId = 11, FlightNumber = "AR803", OriginCityId = 11, DestinationCityId = 10, OriginAirportId = 8, DestinationAirportId = 7, DepartureDate = new DateTime(2026, 11, 4), DepartureTime = new TimeSpan(9, 0, 0), ArrivalTime = new TimeSpan(13, 0, 0), Duration = "4h 00m", EconomySeats = 110, BusinessSeats = 12, TicketPrice = 250.00m, FlightStatus = FlightStatus.Scheduled },
            new Flight { FlightId = 12, FlightNumber = "AR804", OriginCityId = 12, DestinationCityId = 13, OriginAirportId = 9, DestinationAirportId = 10, DepartureDate = new DateTime(2026, 11, 5), DepartureTime = new TimeSpan(10, 0, 0), ArrivalTime = new TimeSpan(12, 30, 0), Duration = "2h 30m", EconomySeats = 100, BusinessSeats = 10, TicketPrice = 180.00m, FlightStatus = FlightStatus.Scheduled },
            new Flight { FlightId = 13, FlightNumber = "AR805", OriginCityId = 13, DestinationCityId = 12, OriginAirportId = 10, DestinationAirportId = 9, DepartureDate = new DateTime(2026, 11, 6), DepartureTime = new TimeSpan(15, 0, 0), ArrivalTime = new TimeSpan(17, 30, 0), Duration = "2h 30m", EconomySeats = 100, BusinessSeats = 10, TicketPrice = 175.00m, FlightStatus = FlightStatus.Scheduled },
            new Flight { FlightId = 14, FlightNumber = "AR806", OriginCityId = 14, DestinationCityId = 12, OriginAirportId = 11, DestinationAirportId = 9, DepartureDate = new DateTime(2026, 11, 7), DepartureTime = new TimeSpan(9, 0, 0), ArrivalTime = new TimeSpan(13, 45, 0), Duration = "4h 45m", EconomySeats = 95, BusinessSeats = 9, TicketPrice = 165.00m, FlightStatus = FlightStatus.Scheduled },
            new Flight { FlightId = 15, FlightNumber = "AR807", OriginCityId = 15, DestinationCityId = 12, OriginAirportId = 12, DestinationAirportId = 9, DepartureDate = new DateTime(2026, 11, 8), DepartureTime = new TimeSpan(11, 0, 0), ArrivalTime = new TimeSpan(16, 30, 0), Duration = "5h 30m", EconomySeats = 95, BusinessSeats = 9, TicketPrice = 170.00m, FlightStatus = FlightStatus.Scheduled },
            new Flight { FlightId = 16, FlightNumber = "AR808", OriginCityId = 16, DestinationCityId = 8, OriginAirportId = 13, DestinationAirportId = 5, DepartureDate = new DateTime(2026, 11, 9), DepartureTime = new TimeSpan(7, 0, 0), ArrivalTime = new TimeSpan(21, 30, 0), Duration = "14h 30m", EconomySeats = 90, BusinessSeats = 8, TicketPrice = 500.00m, FlightStatus = FlightStatus.Scheduled },
            new Flight { FlightId = 17, FlightNumber = "AR809", OriginCityId = 8, DestinationCityId = 17, OriginAirportId = 5, DestinationAirportId = 14, DepartureDate = new DateTime(2026, 11, 10), DepartureTime = new TimeSpan(6, 0, 0), ArrivalTime = new TimeSpan(8, 45, 0), Duration = "2h 45m", EconomySeats = 90, BusinessSeats = 8, TicketPrice = 190.00m, FlightStatus = FlightStatus.Scheduled },
            new Flight { FlightId = 18, FlightNumber = "AR810", OriginCityId = 17, DestinationCityId = 18, OriginAirportId = 14, DestinationAirportId = 15, DepartureDate = new DateTime(2026, 11, 11), DepartureTime = new TimeSpan(9, 0, 0), ArrivalTime = new TimeSpan(12, 0, 0), Duration = "3h 00m", EconomySeats = 85, BusinessSeats = 8, TicketPrice = 160.00m, FlightStatus = FlightStatus.Scheduled },
            new Flight { FlightId = 19, FlightNumber = "AR811", OriginCityId = 18, DestinationCityId = 19, OriginAirportId = 15, DestinationAirportId = 16, DepartureDate = new DateTime(2026, 11, 12), DepartureTime = new TimeSpan(10, 0, 0), ArrivalTime = new TimeSpan(13, 15, 0), Duration = "3h 15m", EconomySeats = 85, BusinessSeats = 8, TicketPrice = 155.00m, FlightStatus = FlightStatus.Scheduled },
            new Flight { FlightId = 20, FlightNumber = "AR812", OriginCityId = 19, DestinationCityId = 1, OriginAirportId = 16, DestinationAirportId = 1, DepartureDate = new DateTime(2026, 11, 13), DepartureTime = new TimeSpan(12, 0, 0), ArrivalTime = new TimeSpan(18, 45, 0), Duration = "6h 45m", EconomySeats = 80, BusinessSeats = 8, TicketPrice = 145.00m, FlightStatus = FlightStatus.Scheduled });
        modelBuilder.Entity<SeatClass>().HasData(
            new SeatClass { SeatClassId = 1, Name = "Economy" },
            new SeatClass { SeatClassId = 2, Name = "Business" });
        modelBuilder.Entity<FlightSchedule>().HasData(
            new FlightSchedule { FlightScheduleId = 1, FlightId = 1, DepartureDate = new DateTime(2030, 6, 15), AvailableEconomySeats = 120, AvailableBusinessSeats = 20, Status = FlightStatus.Scheduled },
            new FlightSchedule { FlightScheduleId = 2, FlightId = 2, DepartureDate = new DateTime(2030, 7, 20), AvailableEconomySeats = 150, AvailableBusinessSeats = 16, Status = FlightStatus.Scheduled },
            new FlightSchedule { FlightScheduleId = 3, FlightId = 3, DepartureDate = new DateTime(2026, 9, 25), AvailableEconomySeats = 140, AvailableBusinessSeats = 12, Status = FlightStatus.Scheduled },
            new FlightSchedule { FlightScheduleId = 4, FlightId = 4, DepartureDate = new DateTime(2026, 9, 26), AvailableEconomySeats = 140, AvailableBusinessSeats = 12, Status = FlightStatus.Scheduled },
            new FlightSchedule { FlightScheduleId = 5, FlightId = 5, DepartureDate = new DateTime(2026, 10, 2), AvailableEconomySeats = 160, AvailableBusinessSeats = 18, Status = FlightStatus.Scheduled },
            new FlightSchedule { FlightScheduleId = 6, FlightId = 6, DepartureDate = new DateTime(2026, 10, 5), AvailableEconomySeats = 160, AvailableBusinessSeats = 18, Status = FlightStatus.Scheduled },
            new FlightSchedule { FlightScheduleId = 7, FlightId = 7, DepartureDate = new DateTime(2026, 10, 8), AvailableEconomySeats = 140, AvailableBusinessSeats = 14, Status = FlightStatus.Scheduled },
            new FlightSchedule { FlightScheduleId = 8, FlightId = 8, DepartureDate = new DateTime(2026, 11, 1), AvailableEconomySeats = 130, AvailableBusinessSeats = 16, Status = FlightStatus.Scheduled },
            new FlightSchedule { FlightScheduleId = 9, FlightId = 9, DepartureDate = new DateTime(2026, 11, 2), AvailableEconomySeats = 120, AvailableBusinessSeats = 14, Status = FlightStatus.Scheduled },
            new FlightSchedule { FlightScheduleId = 10, FlightId = 10, DepartureDate = new DateTime(2026, 11, 3), AvailableEconomySeats = 110, AvailableBusinessSeats = 12, Status = FlightStatus.Scheduled },
            new FlightSchedule { FlightScheduleId = 11, FlightId = 11, DepartureDate = new DateTime(2026, 11, 4), AvailableEconomySeats = 110, AvailableBusinessSeats = 12, Status = FlightStatus.Scheduled },
            new FlightSchedule { FlightScheduleId = 12, FlightId = 12, DepartureDate = new DateTime(2026, 11, 5), AvailableEconomySeats = 100, AvailableBusinessSeats = 10, Status = FlightStatus.Scheduled },
            new FlightSchedule { FlightScheduleId = 13, FlightId = 13, DepartureDate = new DateTime(2026, 11, 6), AvailableEconomySeats = 100, AvailableBusinessSeats = 10, Status = FlightStatus.Scheduled },
            new FlightSchedule { FlightScheduleId = 14, FlightId = 14, DepartureDate = new DateTime(2026, 11, 7), AvailableEconomySeats = 95, AvailableBusinessSeats = 9, Status = FlightStatus.Scheduled },
            new FlightSchedule { FlightScheduleId = 15, FlightId = 15, DepartureDate = new DateTime(2026, 11, 8), AvailableEconomySeats = 95, AvailableBusinessSeats = 9, Status = FlightStatus.Scheduled },
            new FlightSchedule { FlightScheduleId = 16, FlightId = 16, DepartureDate = new DateTime(2026, 11, 9), AvailableEconomySeats = 90, AvailableBusinessSeats = 8, Status = FlightStatus.Scheduled },
            new FlightSchedule { FlightScheduleId = 17, FlightId = 17, DepartureDate = new DateTime(2026, 11, 10), AvailableEconomySeats = 90, AvailableBusinessSeats = 8, Status = FlightStatus.Scheduled },
            new FlightSchedule { FlightScheduleId = 18, FlightId = 18, DepartureDate = new DateTime(2026, 11, 11), AvailableEconomySeats = 85, AvailableBusinessSeats = 8, Status = FlightStatus.Scheduled },
            new FlightSchedule { FlightScheduleId = 19, FlightId = 19, DepartureDate = new DateTime(2026, 11, 12), AvailableEconomySeats = 85, AvailableBusinessSeats = 8, Status = FlightStatus.Scheduled },
            new FlightSchedule { FlightScheduleId = 20, FlightId = 20, DepartureDate = new DateTime(2026, 11, 13), AvailableEconomySeats = 80, AvailableBusinessSeats = 8, Status = FlightStatus.Scheduled });
        modelBuilder.Entity<AirlineReservation.Models.Route>().HasData(
            new AirlineReservation.Models.Route { RouteId = 1, OriginCityId = 1, DestinationCityId = 4, IntermediateStops = "Los Angeles", FlightIds = "1,2", TotalDuration = "3h 15m + 4h 30m (connection)" });
        modelBuilder.Entity<FlightFare>().HasData(
            new FlightFare { FlightFareId = 1, FlightScheduleId = 1, SeatClassId = 1, BasePrice = 329.99m, CurrentPrice = 329.99m },
            new FlightFare { FlightFareId = 2, FlightScheduleId = 1, SeatClassId = 2, BasePrice = 659.98m, CurrentPrice = 659.98m },
            new FlightFare { FlightFareId = 3, FlightScheduleId = 2, SeatClassId = 1, BasePrice = 279.99m, CurrentPrice = 279.99m },
            new FlightFare { FlightFareId = 4, FlightScheduleId = 2, SeatClassId = 2, BasePrice = 559.98m, CurrentPrice = 559.98m },
            new FlightFare { FlightFareId = 5, FlightScheduleId = 3, SeatClassId = 1, BasePrice = 189.50m, CurrentPrice = 189.50m },
            new FlightFare { FlightFareId = 6, FlightScheduleId = 3, SeatClassId = 2, BasePrice = 379.00m, CurrentPrice = 379.00m },
            new FlightFare { FlightFareId = 7, FlightScheduleId = 4, SeatClassId = 1, BasePrice = 179.00m, CurrentPrice = 179.00m },
            new FlightFare { FlightFareId = 8, FlightScheduleId = 4, SeatClassId = 2, BasePrice = 358.00m, CurrentPrice = 358.00m },
            new FlightFare { FlightFareId = 9, FlightScheduleId = 5, SeatClassId = 1, BasePrice = 215.75m, CurrentPrice = 215.75m },
            new FlightFare { FlightFareId = 10, FlightScheduleId = 5, SeatClassId = 2, BasePrice = 431.50m, CurrentPrice = 431.50m },
            new FlightFare { FlightFareId = 11, FlightScheduleId = 6, SeatClassId = 1, BasePrice = 229.99m, CurrentPrice = 229.99m },
            new FlightFare { FlightFareId = 12, FlightScheduleId = 6, SeatClassId = 2, BasePrice = 459.98m, CurrentPrice = 459.98m },
            new FlightFare { FlightFareId = 13, FlightScheduleId = 7, SeatClassId = 1, BasePrice = 349.99m, CurrentPrice = 349.99m },
            new FlightFare { FlightFareId = 14, FlightScheduleId = 7, SeatClassId = 2, BasePrice = 699.98m, CurrentPrice = 699.98m },
            new FlightFare { FlightFareId = 15, FlightScheduleId = 8, SeatClassId = 1, BasePrice = 450.00m, CurrentPrice = 450.00m },
            new FlightFare { FlightFareId = 16, FlightScheduleId = 8, SeatClassId = 2, BasePrice = 900.00m, CurrentPrice = 900.00m },
            new FlightFare { FlightFareId = 17, FlightScheduleId = 9, SeatClassId = 1, BasePrice = 420.00m, CurrentPrice = 420.00m },
            new FlightFare { FlightFareId = 18, FlightScheduleId = 9, SeatClassId = 2, BasePrice = 840.00m, CurrentPrice = 840.00m },
            new FlightFare { FlightFareId = 19, FlightScheduleId = 10, SeatClassId = 1, BasePrice = 260.00m, CurrentPrice = 260.00m },
            new FlightFare { FlightFareId = 20, FlightScheduleId = 10, SeatClassId = 2, BasePrice = 520.00m, CurrentPrice = 520.00m },
            new FlightFare { FlightFareId = 21, FlightScheduleId = 11, SeatClassId = 1, BasePrice = 250.00m, CurrentPrice = 250.00m },
            new FlightFare { FlightFareId = 22, FlightScheduleId = 11, SeatClassId = 2, BasePrice = 500.00m, CurrentPrice = 500.00m },
            new FlightFare { FlightFareId = 23, FlightScheduleId = 12, SeatClassId = 1, BasePrice = 180.00m, CurrentPrice = 180.00m },
            new FlightFare { FlightFareId = 24, FlightScheduleId = 12, SeatClassId = 2, BasePrice = 360.00m, CurrentPrice = 360.00m },
            new FlightFare { FlightFareId = 25, FlightScheduleId = 13, SeatClassId = 1, BasePrice = 175.00m, CurrentPrice = 175.00m },
            new FlightFare { FlightFareId = 26, FlightScheduleId = 13, SeatClassId = 2, BasePrice = 350.00m, CurrentPrice = 350.00m },
            new FlightFare { FlightFareId = 27, FlightScheduleId = 14, SeatClassId = 1, BasePrice = 165.00m, CurrentPrice = 165.00m },
            new FlightFare { FlightFareId = 28, FlightScheduleId = 14, SeatClassId = 2, BasePrice = 330.00m, CurrentPrice = 330.00m },
            new FlightFare { FlightFareId = 29, FlightScheduleId = 15, SeatClassId = 1, BasePrice = 170.00m, CurrentPrice = 170.00m },
            new FlightFare { FlightFareId = 30, FlightScheduleId = 15, SeatClassId = 2, BasePrice = 340.00m, CurrentPrice = 340.00m },
            new FlightFare { FlightFareId = 31, FlightScheduleId = 16, SeatClassId = 1, BasePrice = 500.00m, CurrentPrice = 500.00m },
            new FlightFare { FlightFareId = 32, FlightScheduleId = 16, SeatClassId = 2, BasePrice = 1000.00m, CurrentPrice = 1000.00m },
            new FlightFare { FlightFareId = 33, FlightScheduleId = 17, SeatClassId = 1, BasePrice = 190.00m, CurrentPrice = 190.00m },
            new FlightFare { FlightFareId = 34, FlightScheduleId = 17, SeatClassId = 2, BasePrice = 380.00m, CurrentPrice = 380.00m },
            new FlightFare { FlightFareId = 35, FlightScheduleId = 18, SeatClassId = 1, BasePrice = 160.00m, CurrentPrice = 160.00m },
            new FlightFare { FlightFareId = 36, FlightScheduleId = 18, SeatClassId = 2, BasePrice = 320.00m, CurrentPrice = 320.00m },
            new FlightFare { FlightFareId = 37, FlightScheduleId = 19, SeatClassId = 1, BasePrice = 155.00m, CurrentPrice = 155.00m },
            new FlightFare { FlightFareId = 38, FlightScheduleId = 19, SeatClassId = 2, BasePrice = 310.00m, CurrentPrice = 310.00m },
            new FlightFare { FlightFareId = 39, FlightScheduleId = 20, SeatClassId = 1, BasePrice = 145.00m, CurrentPrice = 145.00m },
            new FlightFare { FlightFareId = 40, FlightScheduleId = 20, SeatClassId = 2, BasePrice = 290.00m, CurrentPrice = 290.00m });
        modelBuilder.Entity<CancellationRule>().HasData(
            new CancellationRule { CancellationRuleId = 1, MinimumDaysBeforeDeparture = 14, MaximumDaysBeforeDeparture = null, RefundPercentage = 100 },
            new CancellationRule { CancellationRuleId = 2, MinimumDaysBeforeDeparture = 7, MaximumDaysBeforeDeparture = 13, RefundPercentage = 75 },
            new CancellationRule { CancellationRuleId = 3, MinimumDaysBeforeDeparture = 0, MaximumDaysBeforeDeparture = 6, RefundPercentage = 25 });
    }
}
