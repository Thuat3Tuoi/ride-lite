using BuildingBlocks.SharedKernel.Exceptions;
using Trip.Application.Abstractions.Data;
using Trip.Application.Abstractions.Messaging;
using Trip.Application.Features.DriverRelease;
using Trip.Domain.Enumerators;
using Trip.Domain.Errors;

namespace Trip.Application.Features.Trip.Commands.CancelTrip;

public sealed class CancelTripHandler(
    ITripReader tripReader,
    ITripWriter tripWriter,
    DriverReleaseDelivery delivery)
    : ICommandHandler<CancelTripCommand, CancelTripResult>
{
    public async Task<CancelTripResult> HandleAsync(
        CancelTripCommand command,
        CancellationToken cancellationToken = default)
    {
        var trip = await tripReader.GetByIdAsync(command.TripId, cancellationToken);
        if (trip is null)
        {
            throw new AppException(TripErrors.NotFound);
        }

        if (trip.Status == TripStatus.COMPLETED || trip.Status == TripStatus.PAID)
        {
            throw new AppException(TripErrors.AlreadyCompleted);
        }

        if (trip.Status == TripStatus.CANCELLED)
        {
            await delivery.ProcessAsync(trip, restartExhausted: true, cancellationToken);
            throw new AppException(TripErrors.AlreadyCancelled);
        }

        try
        {
            trip.Cancel(command.CancelledBy, command.Reason);
        }
        catch (InvalidOperationException)
        {
            throw new AppException(TripErrors.InvalidStatusTransition);
        }

        await tripWriter.SaveChangesAsync(cancellationToken);
        await delivery.ProcessAsync(trip, restartExhausted: false, cancellationToken);

        return new CancelTripResult(
            trip.Id,
            trip.Status.ToString(),
            trip.CancelledBy!.Value.ToString(),
            trip.CancelReason,
            trip.CancelledAt!.Value,
            trip.UpdatedAt
        );
    }
}
