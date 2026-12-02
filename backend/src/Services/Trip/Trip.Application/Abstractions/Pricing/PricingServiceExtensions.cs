using BuildingBlocks.SharedKernel.Exceptions;
using Trip.Domain.Errors;
using TripEntity = Trip.Domain.Entities.Trip;

namespace Trip.Application.Abstractions.Pricing;

internal static class PricingServiceExtensions
{
    public static async Task<TripFare> CalculateFareAsync(
        this IPricingService pricing, TripEntity trip, CancellationToken cancellationToken)
    {
        var fare = await pricing.CalculateFareAsync(
            trip.PickupLatitude, trip.PickupLongitude, trip.DropoffLatitude, trip.DropoffLongitude, cancellationToken);

        if (fare.Amount < 0)
        {
            throw new AppException(TripErrors.InvalidCost);
        }

        return fare;
    }
}
