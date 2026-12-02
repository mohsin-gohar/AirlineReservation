namespace AirlineReservation.DTOs;

/// <summary>Safe user profile DTO. Never exposes Password, PasswordHash, legacy Password, raw payment, or unnecessary PII.</summary>
public record UserProfileDto(
    int UserId,
    string Email,
    string FirstName,
    string LastName,
    string? Address,
    string? PhoneNumber,
    int SkyMiles,
    string Role,
    DateTime CreatedAt,
    DateTime UpdatedAt);
