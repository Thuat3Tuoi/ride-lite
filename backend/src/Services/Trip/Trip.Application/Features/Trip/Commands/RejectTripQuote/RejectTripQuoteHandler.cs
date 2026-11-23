using BuildingBlocks.SharedKernel.Exceptions;
using Trip.Application.Abstractions.Data;
using Trip.Application.Abstractions.Messaging;
using Trip.Domain.Errors;

namespace Trip.Application.Features.Trip.Commands.RejectTripQuote;

public sealed class RejectTripQuoteHandler : ICommandHandler<RejectTripQuoteCommand, RejectTripQuoteResult>
{
    private readonly ITripRepository _tripRepository;

    public RejectTripQuoteHandler(ITripRepository tripRepository)
    {
        _tripRepository = tripRepository;
    }

    public async Task<RejectTripQuoteResult> HandleAsync(
        RejectTripQuoteCommand command,
        CancellationToken cancellationToken = default)
    {
        var trip = await _tripRepository.GetByIdAsync(command.TripId, cancellationToken);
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

        await _tripRepository.SaveChangesAsync(cancellationToken);

        return new RejectTripQuoteResult(
            trip.Id,
            trip.Status.ToString(),
            trip.CancelReason,
            trip.CancelledAt!.Value,
            trip.UpdatedAt
        );
    }
}

