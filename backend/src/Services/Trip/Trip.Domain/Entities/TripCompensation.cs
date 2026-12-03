namespace Trip.Domain.Entities;

public sealed class TripCompensation
{
    public long TripId { get; private set; }
    public Guid Id { get; private set; }
    public long PaymentId { get; private set; }
    public decimal Amount { get; private set; }
    public long? RefundId { get; private set; }
    public DateTimeOffset RequestedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public DateTimeOffset? FailedAt { get; private set; }

    private TripCompensation() { }

    public TripCompensation(long tripId, long paymentId, decimal amount)
    {
        TripId = tripId;
        Id = Guid.NewGuid();
        PaymentId = paymentId;
        Amount = amount;
        var now = DateTimeOffset.UtcNow;
        RequestedAt = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
    }

    public void RecordRefund(long refundId, bool settled, bool failed = false)
    {
        if (refundId <= 0)
        {
            throw new InvalidOperationException("Conflicting compensation refund.");
        }

        if (CompletedAt is not null)
        {
            return;
        }

        RefundId ??= refundId;
        if (settled)
        {
            RefundId = refundId;
            CompletedAt = DateTimeOffset.UtcNow;
            FailedAt = null;
        }
        else if (failed && FailedAt is null)
        {
            RefundId = refundId;
            FailedAt = DateTimeOffset.UtcNow;
        }
    }
}
