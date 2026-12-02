using BuildingBlocks.SharedKernel.Exceptions;
using Trip.Application.Abstractions.Data;
using Trip.Application.Abstractions.Messaging;
using Trip.Domain.Errors;

namespace Trip.Application.Features.Trip.Commands.RejectTripQuote;

public sealed class RejectTripQuoteHandler : ICommandHandler<RejectTripQuoteCommand, RejectTripQuoteResult>
{
    private readonly ITripReader _tripReader;
    private readonly ITripWriter _tripWriter;

    public RejectTripQuoteHandler(ITripReader tripReader, ITripWriter tripWriter)
    {
        _tripReader = tripReader;
        _tripWriter = tripWriter;
    }

    public async Task<RejectTripQuoteResult> HandleAsync(
        RejectTripQuoteCommand command,
        CancellationToken cancellationToken = default)
    {
        var trip = await _tripReader.GetByIdAsync(command.TripId, cancellationToken);
        if (trip is null)
        {
            throw new AppException(TripErrors.NotFound);
        }

        try
        {
            trip.RejectQuote(command.Reason);
        }
        catch (InvalidOperationException)
        {
            throw new AppException(TripErrors.InvalidStatusTransition);
        }

        await _tripWriter.SaveChangesAsync(cancellationToken);

        return new RejectTripQuoteResult(
            trip.Id,
            trip.Status.ToString(),
            trip.CancelReason,
            trip.CancelledAt!.Value,
            trip.UpdatedAt
        );
    }
}

