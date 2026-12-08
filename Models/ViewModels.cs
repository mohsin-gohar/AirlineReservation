using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace AirlineReservation.Models;

public class FlightSearchViewModel
{
    public int OriginCityId { get; set; }
    public int DestinationCityId { get; set; }
    // Origin/destination may be supplied either as a selected city id (homepage dropdowns) or as
    // free text (search page). At least one of id/text must resolve to a city — validated in the controller.
    [StringLength(100)] public string? OriginText { get; set; }
    [StringLength(100)] public string? DestinationText { get; set; }
    [Required, DataType(DataType.Date)] public DateTime DepartureDate { get; set; }
    [DataType(DataType.Date)] public DateTime? ReturnDate { get; set; }
    [NotMapped] public DateTime? RangeEndDate { get; set; }
    [Range(1, 99)] public int Adults { get; set; } = 1;
    [Range(0, 99)] public int Children { get; set; }
    [Range(0, 99)] public int Seniors { get; set; }
    public int SeatClassId { get; set; } = 1;
    public TripType TripType { get; set; } = TripType.OneWay;
    [NotMapped] public int TravelerCount => Adults + Children + Seniors;
}


public class BookingRequest
{
    [Required] public int FlightId { get; set; }
    // Connecting / multi-leg journey: every flight id in travel order. When it has more than one
    // entry the booking reserves all legs atomically and persists them as normalized ItineraryLeg rows.
    // FlightId remains the first leg for backward compatibility with one-way / round-trip flows.
    public List<int> LegFlightIds { get; set; } = new();
    // Round-trip: the selected return flight. Null for one-way bookings. When set, the
    // booking reserves seats on both legs atomically and persists them under one Itinerary.
    public int? ReturnFlightId { get; set; }
    // Round-trip: the requested return date carried from the search step so the exact date can be
    // re-validated server-side at every subsequent step (not just the initial search).
    [DataType(DataType.Date)] public DateTime? ReturnDate { get; set; }
    [Range(1, 99)] public int NumberOfAdults { get; set; } = 1;
    [Range(0, 99)] public int NumberOfChildren { get; set; }
    [Range(0, 99)] public int NumberOfSeniors { get; set; }
    // Search context carried from the results page so the booking charges the cabin the guest selected.
    [Range(1, 99)] public int SeatClassId { get; set; } = 1;
    public TripType TripType { get; set; } = TripType.OneWay;
    public List<PassengerInput> Passengers { get; set; } = new();
    public string? CreditCardNumber { get; set; }
    // Phase 7 — stable across session retries so a repeated purchase cannot double-charge.
    public string IdempotencyKey { get; set; } = Guid.NewGuid().ToString("N");
    [StringLength(150)] public string? EmergencyContactName { get; set; }
    [Phone, StringLength(25)] public string? EmergencyContactPhone { get; set; }
    // Optional promo code; validated and priced server-side (never trusted from the client).
    [StringLength(40)] public string? PromoCode { get; set; }
    // Optional passenger-to-seat choices for the primary flight (in passenger order).
    public List<string> SeatNumbers { get; set; } = new();
    [NotMapped] public int PassengerCount => NumberOfAdults + NumberOfChildren + NumberOfSeniors;
    [NotMapped] public string SeatClassName => SeatClassId == 2 ? "Business" : "Economy";
    // Authoritative per-traveler fare, resolved server-side on every step. Never trusted from the client.
    [NotMapped] public decimal FarePerTraveler { get; set; }
    // Round-trip return-leg per-traveler fare (0 for one-way). Resolved server-side.
    [NotMapped] public decimal ReturnFarePerTraveler { get; set; }
    [NotMapped] public bool IsRoundTrip => ReturnFlightId.HasValue;
    [NotMapped] public decimal TotalPrice => decimal.Round((FarePerTraveler + ReturnFarePerTraveler) * PassengerCount, 2);
}
public class PassengerInput
{
    [Required] public string FirstName { get; set; } = string.Empty;
    [Required] public string LastName { get; set; } = string.Empty;
    [Required] public string PassengerType { get; set; } = "Adult";
    public string? PassportNumber { get; set; }
}

public class RegisterViewModel
{
    [Required, EmailAddress] public string Email { get; set; } = string.Empty;
    [Required, StringLength(100, MinimumLength = 8), DataType(DataType.Password)] public string Password { get; set; } = string.Empty;
    [Required] public string FirstName { get; set; } = string.Empty;
    [Required] public string LastName { get; set; } = string.Empty;
    // Aptech registration fields (Section 3.1): address, phone, gender, age and a preferred
    // payment method. The raw card number is never persisted — only a masked reference is stored.
    [StringLength(250)] public string? Address { get; set; }
    [Phone, StringLength(25)] public string? Phone { get; set; }
    [StringLength(20)] public string? Gender { get; set; }
    [Range(0, 120)] public int? Age { get; set; }
    [StringLength(50)] public string? PreferredPaymentMethod { get; set; }
}

public class ForgotPasswordViewModel
{
    [Required, EmailAddress] public string Email { get; set; } = string.Empty;
}

public class ResetPasswordViewModel
{
    [Required] public string Token { get; set; } = string.Empty;
    [Required, StringLength(100, MinimumLength = 8), DataType(DataType.Password)] public string Password { get; set; } = string.Empty;
    [Required, DataType(DataType.Password), Compare(nameof(Password), ErrorMessage = "The passwords do not match.")] public string ConfirmPassword { get; set; } = string.Empty;
}

public class ProfileEditViewModel
{
    public int UserId { get; set; }
    [Required, StringLength(50)] public string FirstName { get; set; } = string.Empty;
    [Required, StringLength(50)] public string LastName { get; set; } = string.Empty;
    [Required, EmailAddress, StringLength(150)] public string Email { get; set; } = string.Empty;
    [Phone, StringLength(25)] public string? PhoneNumber { get; set; }
    [StringLength(250)] public string? Address { get; set; }
    [StringLength(20)] public string? Gender { get; set; }
    [Range(0, 120)] public int? Age { get; set; }
    [StringLength(50)] public string? PreferredCreditCard { get; set; }
}

public class RescheduleViewModel
{
    public int BookingId { get; set; }
    public string? Reference { get; set; }
    public string? Route { get; set; }
    public DateTime CurrentDeparture { get; set; }
    public decimal CurrentTotal { get; set; }
    public List<AirlineReservation.Models.Flight> AlternativeFlights { get; set; } = new();
    /// <summary>Booked cabin carried forward so rescheduling never silently drops Business back to Economy.</summary>
    public int SeatClassId { get; set; } = 1;
    public string SeatClassName => SeatClassId == 2 ? "Business" : "Economy";
    public int PassengerCount { get; set; } = 1;
    /// <summary>Effective per-traveler fare (booking cabin + advance-purchase policy) keyed by flight id.</summary>
    public Dictionary<int, decimal> FaresByFlightId { get; set; } = new();
}

public class UserWithStats
{
    public User User { get; set; } = null!;
    public int ActiveBookings { get; set; }
}

public class AdminUserCreateViewModel
{
    [Required, StringLength(50)] public string FirstName { get; set; } = string.Empty;
    [Required, StringLength(50)] public string LastName { get; set; } = string.Empty;
    [Required, EmailAddress, StringLength(100)] public string Email { get; set; } = string.Empty;
    [Required, MinLength(8)] public string Password { get; set; } = string.Empty;
    [Phone] public string? PhoneNumber { get; set; }
    public UserRole Role { get; set; } = UserRole.RegisteredUser;
}

public class AdminUserEditViewModel
{
    public int UserId { get; set; }
    [Required, StringLength(50)] public string FirstName { get; set; } = string.Empty;
    [Required, StringLength(50)] public string LastName { get; set; } = string.Empty;
    [Required, EmailAddress, StringLength(100)] public string Email { get; set; } = string.Empty;
    [Phone] public string? PhoneNumber { get; set; }
    public UserRole Role { get; set; } = UserRole.RegisteredUser;
    public int SkyMiles { get; set; }
}

public class FlightStatusViewModel
{
    [StringLength(20)] public string? FlightNumber { get; set; }
    [DataType(DataType.Date)] public DateTime? FlightDate { get; set; }
    public Flight? Flight { get; set; }
    [NotMapped] public string Indicator => Flight?.FlightStatus switch
    {
        Models.FlightStatus.Delayed => "Delayed",
        Models.FlightStatus.Cancelled => "Cancelled",
        Models.FlightStatus.Completed => "Arrived",
        _ => "On Time"
    };
}
