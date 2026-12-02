using MatchingPricing.Application.Abstractions.Messaging;
using MatchingPricing.Application.Features.Assignment.Commands.ReleaseDriver;
using RideLite.Messaging;

namespace MatchingPricing.Infrastructure.Services.Messaging;

public sealed class MatchingEventHandler(ICommandHandler<ReleaseDriverCommand, bool> release) : IRideEventHandler
{
    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        if (message.Name is not (RideEventNames.RideCompleted or RideEventNames.RideCancelled))
        {
            throw new InvalidOperationException("Unexpected MatchingPricing event.");
        }

        await release.HandleAsync(new ReleaseDriverCommand(message.TripId), cancellationToken);
    }
}
