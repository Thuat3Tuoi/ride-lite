namespace Trip.Application.Abstractions.Pricing;

public interface ITripMatchingClient
{
    Task StartMatchingAsync(long tripId, CancellationToken cancellationToken);
    Task ReleaseDriverAsync(long tripId, CancellationToken cancellationToken);
}
