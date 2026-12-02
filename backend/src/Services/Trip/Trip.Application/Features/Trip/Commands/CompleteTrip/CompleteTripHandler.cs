using BuildingBlocks.SharedKernel.Exceptions;
using Trip.Application.Abstractions.Data;
using Trip.Application.Abstractions.Messaging;
using Trip.Application.Features.DriverRelease;
using Trip.Domain.Enumerators;
using Trip.Domain.Errors;

namespace Trip.Application.Features.Trip.Commands.CompleteTrip;

public sealed class CompleteTripHandler(
    ITripReader tripReader,
    ITripWriter tripWriter,
    DriverReleaseDelivery delivery)
    : ICommandHandler<CompleteTripCommand, CompleteTripResult>
{
    public async Task<CompleteTripResult> HandleAsync(
        CompleteTripCommand command,
        CancellationToken cancellationToken = default)
    {
        var trip = await tripReader.GetByIdAsync(command.TripId, cancellationToken);
        if (trip is null)
        {
            throw new AppException(TripErrors.NotFound);
        }

        var alreadyCompleted = trip.Status == TripStatus.COMPLETED;
        if (!alreadyCompleted)
        {
            try
            {
                trip.CompleteTrip();
            }
            catch (InvalidOperationException)
            {
                throw new AppException(TripErrors.InvalidStatusTransition);
            }

            await tripWriter.SaveChangesAsync(cancellationToken);
        }

        await delivery.ProcessAsync(trip, restartExhausted: alreadyCompleted, cancellationToken);

        return new CompleteTripResult(
            trip.Id,
            trip.Status.ToString(),
            trip.CompletedAt!.Value,
            trip.UpdatedAt
        );
    }
}
