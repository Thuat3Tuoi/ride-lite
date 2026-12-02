using BuildingBlocks.SharedKernel.Retry;
using Trip.Application.Abstractions.Data;
using Trip.Application.Abstractions.Pricing;
using Trip.Domain.Errors;
using TripEntity = Trip.Domain.Entities.Trip;

namespace Trip.Application.Features.DriverRelease;

public sealed class DriverReleaseDelivery(ITripRepository trips, ITripMatchingClient matching, RetryExecutor executor)
{
    public async Task ProcessAsync(TripEntity trip, bool restartExhausted, CancellationToken cancellationToken)
    {
        if (trip.DriverRelease is not { } release)
        {
            return;
        }

        if (restartExhausted && release.Status == RetryStatus.Exhausted)
        {
            release.Restart();
            if (!await trips.TrySaveRetryAsync(cancellationToken))
            {
                return;
            }
        }

        await executor.TryRunAsync(release, trips.TrySaveRetryAsync,
            token => matching.ReleaseDriverAsync(trip.Id, token),
            TripErrors.MatchingPricingUnavailable,
            cancellationToken);
    }
}
