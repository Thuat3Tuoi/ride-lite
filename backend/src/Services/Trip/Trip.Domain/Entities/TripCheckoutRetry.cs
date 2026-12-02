using BuildingBlocks.SharedKernel.Retry;

namespace Trip.Domain.Entities;

public sealed class TripCheckoutRetry : RetryJob
{
    public TripCheckoutRetry()
    {
        NextAttemptAt = null;
    }

    public long TripId { get; private set; }
    public long? CheckoutPaymentId { get; private set; }
    public bool AwaitingPayment { get; private set; }

    public void RecordCheckout(long paymentId, bool awaitingPayment)
    {
        CheckoutPaymentId = paymentId;
        AwaitingPayment = awaitingPayment;
        if (Status != RetryStatus.Succeeded)
        {
            RecordExternalOutcome(RetryStatus.Succeeded, RetryResult.Succeeded);
        }
    }

    public void RejectCheckout(int errorCode) =>
        RecordExternalOutcome(RetryStatus.Rejected, RetryResult.Rejected, errorCode);

    public void StartNewCheckout()
    {
        CheckoutPaymentId = null;
        AwaitingPayment = false;
        Restart(clearLastResult: true);
        NextAttemptAt = null;
    }
}
