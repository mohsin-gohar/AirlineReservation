using System.ComponentModel.DataAnnotations;
using AirlineReservation.Models;
namespace AirlineReservation.DTOs;
public record RegisterRequest([Required, EmailAddress] string Email, [Required, MinLength(8)] string Password, [Required] string FirstName, [Required] string LastName);
public record LoginRequest([Required] string Email, [Required] string Password);
public record ForgotPasswordRequest([Required, EmailAddress] string Email);
public record ResetPasswordRequest([Required] string Token, [Required, MinLength(8)] string NewPassword);
public record TokenResponse(string Token, DateTime ExpiresAt, string Role);
public record FlightSearchRequest(string? Origin, string? Destination, [Required] DateTime DepartureDate, DateTime? ReturnDate, string SeatClass = "Economy", int Adults = 1, int Children = 0, int Seniors = 0, int OriginCityId = 0, int DestinationCityId = 0);
public record BookingRequestDto([Required] int FlightId, int Adults = 1, int Children = 0, int Seniors = 0, string? CreditCardNumber = null, List<PassengerInput>? Passengers = null, string? IdempotencyKey = null, int SeatClassId = 1, TripType TripType = TripType.OneWay, string? EmergencyContactName = null, string? EmergencyContactPhone = null, int? ReturnFlightId = null, DateTime? ReturnDate = null, List<int>? LegFlightIds = null, string? PromoCode = null, List<string>? SeatNumbers = null);
public record ProfileUpdateRequest(string? Address, string? PhoneNumber, string? PreferredCreditCardNumber, string? FirstName, string? LastName);
public record SeatAdjustmentRequest(int EconomySeats, int BusinessSeats);
public record OverrideStatusRequest(BookingStatus Status);

public record PaymentOperationRequest([Required] int BookingId, [Range(0.01, double.MaxValue)] decimal Amount, [Required] string IdempotencyKey);

public record FlightAdminRequest(
    string FlightNumber,
    int OriginCityId,
    int DestinationCityId,
    int? OriginAirportId,
    int? DestinationAirportId,
    DateTime DepartureDate,
    TimeSpan DepartureTime,
    TimeSpan ArrivalTime,
    string Duration,
    int EconomySeats,
    int BusinessSeats,
    decimal TicketPrice,
    FlightStatus FlightStatus);

// Explicit response projections. Admin APIs must never return EF entities or navigation
// graphs (RowVersion, Schedules→Fares, Booking→Flight/Passengers/Payments, PasswordHash).
public record FlightResponse(
    int FlightId, string FlightNumber, int OriginCityId, int DestinationCityId,
    int? OriginAirportId, int? DestinationAirportId, DateTime DepartureDate,
    TimeSpan DepartureTime, TimeSpan ArrivalTime, string Duration,
    int EconomySeats, int BusinessSeats, decimal TicketPrice, FlightStatus FlightStatus);

public record BookingResponse(
    int BookingId, int UserId, int FlightId, BookingType BookingType, BookingStatus BookingStatus,
    int NumberOfAdults, int NumberOfChildren, int NumberOfSeniors, int SeatClassId,
    decimal TotalPrice, DateTime DepartureDate, string? ConfirmationNumber,
    string? BlockingNumber, string? CancellationNumber, DateTime BookingDate, DateTime? UpdatedAt);

public record PaymentResponse(
    int PaymentId, int BookingId, decimal Amount, string CreditCardNumberMasked,
    PaymentTransactionType TransactionType, PaymentStatus Status,
    string? IdempotencyKey, DateTime TransactionDate);

public record PaymentOperationResponse(
    int PaymentOperationId, string OperationKey, string CorrelationId, int BookingId,
    PaymentTransactionType TransactionType, decimal Amount, PaymentOperationStatus Status,
    string? ProviderTransactionId, string? FailureReason, DateTime CreatedAt, DateTime UpdatedAt,
    DateTime? ReconciledAt, string? ReconciliationNote);

public record CityResponse(
    int CityId, string CityName, string? StateOrRegion, string? Country,
    int? NearestServicedCityId, string? NearestServicedCityName,
    decimal? DistanceToNearestServicedCity);

public record SkyMilesTransactionResponse(
    int SkyMilesTransactionId, int MilesChange, string? Reason, DateTime Date);
public class CancellationRuleRequest
{
    [Range(0, 3650)] public int MinimumDaysBeforeDeparture { get; set; }
    [Range(0, 3650)] public int? MaximumDaysBeforeDeparture { get; set; }
    [Range(0, 100)] public decimal RefundPercentage { get; set; }
}
