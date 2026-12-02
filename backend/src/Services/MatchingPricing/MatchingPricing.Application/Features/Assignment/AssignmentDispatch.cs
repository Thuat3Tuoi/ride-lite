using MatchingPricing.Application.Abstractions.Data;
using MatchingPricing.Domain.Entities;
using MatchingPricing.Domain.Enumerators;

namespace MatchingPricing.Application.Features.Assignment;

public sealed class AssignmentDispatch(
    IDriverAssignmentRepository assignments,
    IDriverRepository drivers,
    IDispatchTripClient trips,
    DriverMatchingOptions options)
{
    public async Task<bool> ContinueAsync(long tripId, DispatchTrip? trip, CancellationToken cancellationToken)
    {
        var offers = await assignments.GetByTripIdAsync(tripId, cancellationToken);
        return await ContinueAsync(tripId, trip, offers, cancellationToken);
    }

    public Task<bool> ProcessExpiredAsync(long tripId, CancellationToken cancellationToken) =>
        assignments.InTripTransactionAsync(tripId, async () =>
        {
            var offers = await assignments.GetByTripIdAsync(tripId, cancellationToken);
            var now = DateTimeOffset.UtcNow;
            if (!offers.Any(offer => offer.IsDue(now)))
            {
                return false;
            }

            var trip = await trips.GetTripAsync(tripId, cancellationToken);
            return await ContinueAsync(tripId, trip, offers, cancellationToken);
        }, cancellationToken);

    private async Task<bool> ContinueAsync(
        long tripId, DispatchTrip? trip, IReadOnlyList<DriverAssignment> offers, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var offer in offers.Where(offer => offer.IsDue(now) && trip?.HasAccepted(offer.DriverId) != true))
        {
            offer.Expire();
        }

        var offered = false;
        if (trip is { IsSearching: true } && !offers.Any(offer => offer.Status == AssignmentStatus.ACCEPTED))
        {
            offered = await OfferNextAsync(tripId, trip, offers, cancellationToken);
        }
        else if (trip is { IsSearching: false })
        {
            CancelPending(offers, trip);
        }

        await assignments.SaveChangesAsync(cancellationToken);
        return offered;
    }

    private async Task<bool> OfferNextAsync(
        long tripId, DispatchTrip trip, IReadOnlyList<DriverAssignment> offers, CancellationToken cancellationToken)
    {
        var failedOffers = offers.Count(offer => offer.Status is AssignmentStatus.REJECTED or AssignmentStatus.EXPIRED);
        if (failedOffers <= options.MaxRetries)
        {
            if (offers.Any(offer => offer.Status == AssignmentStatus.OFFERED))
            {
                return false;
            }

            var nearby = await drivers.GetAvailableNearbyDriversAsync(
                trip.PickupLatitude, trip.PickupLongitude, limit: 1,
                excludedDriverIds: offers.Select(offer => offer.DriverId).Distinct().ToArray(),
                cancellationToken: cancellationToken);
            if (nearby.FirstOrDefault() is { } driver)
            {
                var previous = offers.MaxBy(offer => offer.Id);
                var duration = previous?.ExpiresAt - previous?.OfferedAt;
                await assignments.AddAsync(DriverAssignment.Create(tripId, driver.Id, duration), cancellationToken);
                return true;
            }
        }

        CancelPending(offers, trip);
        await trips.MarkNoDriverAsync(tripId, cancellationToken);
        return false;
    }

    private static void CancelPending(IEnumerable<DriverAssignment> offers, DispatchTrip trip)
    {
        // Preserve an offer when Trip accepted it before a previous Matching transaction rolled back.
        foreach (var offer in offers.Where(offer => offer.Status == AssignmentStatus.OFFERED && !trip.HasAccepted(offer.DriverId)))
        {
            offer.Cancel();
        }
    }
}
