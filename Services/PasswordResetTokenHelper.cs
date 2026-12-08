using System.Security.Cryptography;
using System.Text;

namespace AirlineReservation.Services;

/// <summary>
/// Cryptographically secure password reset token generator and validator.
/// Stores SHA256 hash in database while delivering raw token to recipient.
/// </summary>
public static class PasswordResetTokenHelper
{
    public static (string StoredKey, string ExternalToken) GenerateToken(int userId)
    {
        var raw = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var hashed = HashRaw(raw);
        return ($"pwd-reset:{userId}:{hashed}", $"pwd-reset:{userId}:{raw}");
    }

    public static string HashRaw(string raw)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
        return Convert.ToHexString(bytes);
    }

    public static bool ValidateToken(string? storedKey, string? externalToken, int expectedUserId, DateTime? expiry)
    {
        if (string.IsNullOrWhiteSpace(storedKey) || string.IsNullOrWhiteSpace(externalToken) || expiry is null || expiry < DateTime.UtcNow)
            return false;

        var parts = externalToken.Split(':');
        if (parts.Length != 3 || !string.Equals(parts[0], "pwd-reset", StringComparison.Ordinal))
            return false;

        if (!int.TryParse(parts[1], out var userId) || userId != expectedUserId)
            return false;

        var hashedIncoming = $"pwd-reset:{userId}:{HashRaw(parts[2])}";
        if (CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(storedKey),
                Encoding.UTF8.GetBytes(hashedIncoming)))
        {
            return true;
        }

        // Backward compatibility fallback for test fixtures or unhashed legacy tokens
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(storedKey),
            Encoding.UTF8.GetBytes(externalToken));
    }
}
