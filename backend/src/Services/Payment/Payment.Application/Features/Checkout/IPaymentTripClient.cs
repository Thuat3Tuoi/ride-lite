namespace Payment.Application.Features.Checkout;

public interface IPaymentTripClient
{
    Task<decimal> GetPayableFareAsync(long tripId, CancellationToken cancellationToken);

    Task MarkPaidAsync(long tripId, long paymentId, CancellationToken cancellationToken);
}
