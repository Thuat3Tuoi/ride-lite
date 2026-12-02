using MatchingPricing.Application.Abstractions.Data;
using MatchingPricing.Application.Abstractions.Messaging;

namespace MatchingPricing.Application.Features.Assignment.Commands.ReleaseDriver;

public sealed class ReleaseDriverHandler(IDriverAssignmentRepository assignments, IDriverRepository drivers)
    : ICommandHandler<ReleaseDriverCommand, bool>
{
    public Task<bool> HandleAsync(ReleaseDriverCommand command, CancellationToken cancellationToken = default) =>
        assignments.InTripTransactionAsync(command.TripId, async () =>
        {
            var assignment = await assignments.GetAcceptedAssignmentForTripAsync(command.TripId, cancellationToken);
            if (assignment is null)
            {
                return false;
            }

            var driver = await drivers.GetForUpdateAsync(assignment.DriverId, cancellationToken);
            if (driver?.TryFinishTrip(command.TripId) != true)
            {
                return false;
            }

            await drivers.SaveChangesAsync(cancellationToken);
            return true;
        }, cancellationToken);
}
