using BuildingBlocks.SharedKernel.Exceptions;
using MatchingPricing.Application.Abstractions.Data;
using MatchingPricing.Application.Abstractions.Messaging;
using MatchingPricing.Domain.Errors;

namespace MatchingPricing.Application.Features.Assignment.Commands.StartDispatch;

public sealed class StartDispatchHandler(
    IDriverAssignmentRepository assignments,
    IDispatchTripClient trips,
    AssignmentDispatch dispatch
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
            return await dispatch.ContinueAsync(command.TripId, trip, cancellationToken);
        }, cancellationToken);
    }
}
