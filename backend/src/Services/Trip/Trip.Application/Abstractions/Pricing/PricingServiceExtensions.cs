using BuildingBlocks.SharedKernel.Exceptions;
using Trip.Application.Abstractions.Data;
using Trip.Domain.Enumerators;
using Trip.Domain.Errors;
using TripEntity = Trip.Domain.Entities.Trip;

namespace Trip.Application.Abstractions.Pricing;

internal static class PricingServiceExtensions
{
    public static async Task<TripFare> CalculateFareAsync(
        this IPricingService pricing, TripEntity trip, ITripWriter writer, CancellationToken cancellationToken)
    {
        try
        {
            var fare = await pricing.CalculateFareAsync(
                trip.PickupLatitude, trip.PickupLongitude, trip.DropoffLatitude, trip.DropoffLongitude, cancellationToken);
            if (fare.Amount < 0)
            {
                throw new AppException(TripErrors.InvalidCost);
            }

            return fare;
        }
        catch (AppException exception) when (exception.Error == TripErrors.MatchingRequestRejected)
        {
            await CancelRejectedTripAsync(trip, writer, cancellationToken);
            throw new RejectedTripMatchingException(trip.Id);
        }
    }

    public static async Task StartMatchingAsync(
        this ITripMatchingClient matching, TripEntity trip, ITripWriter writer, CancellationToken cancellationToken)
    {
        try
        {
            await matching.StartMatchingAsync(trip.Id, cancellationToken);
        }
        catch (AppException exception) when (exception.Error == TripErrors.MatchingRequestRejected)
        {
            await CancelRejectedTripAsync(trip, writer, cancellationToken);
            throw new RejectedTripMatchingException(trip.Id);
        }
    }

    private static Task CancelRejectedTripAsync(TripEntity trip, ITripWriter writer, CancellationToken cancellationToken)
    {
        trip.Cancel(CancelledBy.SYSTEM, TripErrors.MatchingRequestRejected.Message);
        return writer.SaveChangesAsync(cancellationToken);
    }
}
