using BuildingBlocks.SharedKernel.Retry;
using Trip.Application.Abstractions.Data;
using Trip.Application.Abstractions.Pricing;
using Trip.Domain.Errors;
using TripEntity = Trip.Domain.Entities.Trip;

namespace Trip.Application.Features.DriverRelease;

public sealed class DriverReleaseDelivery(ITripWriter tripWriter, ITripMatchingClient matching, RetryExecutor executor)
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
            if (!await tripWriter.TrySaveRetryAsync(cancellationToken))
            {
                return;
            }
        }

        await executor.TryRunAsync(release, tripWriter.TrySaveRetryAsync,
            token => matching.ReleaseDriverAsync(trip.Id, token),
            TripErrors.MatchingPricingUnavailable,
            cancellationToken);
    }
}
