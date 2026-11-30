using BuildingBlocks.SharedKernel.Exceptions;
using MatchingPricing.Application.Abstractions.Data;
using MatchingPricing.Application.Abstractions.Messaging;
using MatchingPricing.Domain.Entities;
using MatchingPricing.Domain.Errors;

namespace MatchingPricing.Application.Features.Assignment.Commands.StartDispatch;

public sealed class StartDispatchHandler(
    IDriverAssignmentRepository assignments,
    IDriverRepository drivers,
    IDispatchTripClient trips
) : ICommandHandler<StartDispatchCommand, bool>
{
    public Task<bool> HandleAsync(
        StartDispatchCommand command,
        CancellationToken cancellationToken = default)
    {
        return assignments.InTripTransactionAsync(command.TripId, async () =>
        {
            var trip = await trips.GetTripAsync(command.TripId, cancellationToken)
                ?? throw new AppException(MatchingPricingErrors.TripNotSearching);
            if (!trip.IsSearching)
            {
                return false;
            }

            var offers = await assignments.GetByTripIdAsync(command.TripId, cancellationToken);
            if (offers.Count > 0)
            {
                return false;
            }

            var nearby = await drivers.GetAvailableNearbyDriversAsync(
                trip.PickupLatitude, trip.PickupLongitude, limit: 1, cancellationToken: cancellationToken);
            var driver = nearby.FirstOrDefault();
            if (driver is null)
            {
                await trips.MarkNoDriverAsync(command.TripId, cancellationToken);
                return false;
            }

            await assignments.AddAsync(DriverAssignment.Create(command.TripId, driver.Id), cancellationToken);
            await assignments.SaveChangesAsync(cancellationToken);
            return true;
        }, cancellationToken);
    }
}
