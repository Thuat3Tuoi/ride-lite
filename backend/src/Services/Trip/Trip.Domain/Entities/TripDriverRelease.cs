using BuildingBlocks.SharedKernel.Retry;

namespace Trip.Domain.Entities;

public sealed class TripDriverRelease : RetryJob
{
    public long TripId { get; private set; }
}
