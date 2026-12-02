using BuildingBlocks.SharedKernel.Exceptions;
using Trip.Application.Abstractions.Data;
using Trip.Application.Abstractions.Messaging;
using Trip.Domain.Errors;

namespace Trip.Application.Features.Trip.Commands.MarkTripPaymentFailed;

public sealed class MarkTripPaymentFailedHandler : ICommandHandler<MarkTripPaymentFailedCommand, MarkTripPaymentFailedResult>
{
    private readonly ITripReader _tripReader;
    private readonly ITripWriter _tripWriter;

    public MarkTripPaymentFailedHandler(ITripReader tripReader, ITripWriter tripWriter)
    {
        _tripReader = tripReader;
        _tripWriter = tripWriter;
    }

    public async Task<MarkTripPaymentFailedResult> HandleAsync(
        MarkTripPaymentFailedCommand command,
        CancellationToken cancellationToken = default)
    {
        var trip = await _tripReader.GetByIdAsync(command.TripId, cancellationToken);
        if (trip is null)
        {
            throw new AppException(TripErrors.NotFound);
        }

        try
        {
            trip.MarkPaymentFailed(command.Reason);
        }
        catch (InvalidOperationException)
        {
            throw new AppException(TripErrors.InvalidStatusTransition);
        }

        await _tripWriter.SaveChangesAsync(cancellationToken);

        return new MarkTripPaymentFailedResult(
            trip.Id,
            trip.Status.ToString(),
            trip.PaymentFailureReason,
            trip.UpdatedAt
        );
    }
}

