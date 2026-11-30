namespace MatchingPricing.Application.Features.Assignment;

public interface IDispatchTripClient
{
    Task<DispatchTrip?> GetTripAsync(long tripId, CancellationToken cancellationToken);
    Task MarkNoDriverAsync(long tripId, CancellationToken cancellationToken);
    Task AcceptDriverAsync(long tripId, long driverId, CancellationToken cancellationToken);
}
