using BuildingBlocks.SharedKernel.Retry;

namespace Payment.Domain.Entities;

public sealed class TripPaymentSync : RetryJob
{
    public long PaymentId { get; private set; }
    public long TripId { get; private set; }

    private TripPaymentSync() { }

    public TripPaymentSync(Payment payment)
    {
        PaymentId = payment.Id;
        TripId = payment.TripId;
    }
}
