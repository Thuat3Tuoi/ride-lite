namespace Trip.Application.Abstractions.Payment;

public static class TripPaymentMethods
{
    public const string Cash = "CASH";

    public static string? Normalize(string? method) => method?.Trim().ToUpperInvariant();
}
