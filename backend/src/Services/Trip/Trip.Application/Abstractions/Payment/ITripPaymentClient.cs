namespace Trip.Application.Abstractions.Payment;

public interface ITripPaymentClient
{
    Task<bool> IsMethodAvailableAsync(string paymentMethod, CancellationToken cancellationToken);

    Task<TripCheckout> StartCheckoutAsync(
        long tripId,
        string paymentMethod,
        decimal amount,
        Guid attemptId,
        CancellationToken cancellationToken);
}

public sealed record TripCheckout(long PaymentId, bool AwaitingPayment)
{
    public string? GetCheckoutUrl(string? method) =>
        AwaitingPayment && method is not (null or TripPaymentMethods.Cash)
            ? $"/api/payments/{PaymentId}/checkout"
            : null;
}
