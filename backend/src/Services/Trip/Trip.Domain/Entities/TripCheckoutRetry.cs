using BuildingBlocks.SharedKernel.Retry;

namespace Trip.Domain.Entities;

public sealed class TripCheckoutRetry : RetryJob
{
    public long TripId { get; private set; }
    public long? CheckoutPaymentId { get; private set; }
    public bool AwaitingPayment { get; private set; }

    public void RecordCheckout(long paymentId, bool awaitingPayment)
    {
        CheckoutPaymentId = paymentId;
        AwaitingPayment = awaitingPayment;
    }

    public void StartNewCheckout()
    {
        CheckoutPaymentId = null;
        AwaitingPayment = false;
        Restart(clearLastResult: true);
    }
}
