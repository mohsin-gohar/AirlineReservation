namespace AirlineReservation.Services;

/// <summary>
/// Masks a payment card / preferred-payment reference so only the last four digits are ever
/// retained. Raw card numbers are never persisted (Aptech Section 3.1 / PCI-conscious demo).
/// </summary>
public static class PaymentMask
{
    public static string Mask(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "****";
        var digits = new string(raw.Where(char.IsDigit).ToArray());
        return digits.Length >= 4 ? $"****{digits[^4..]}" : "****";
    }
}