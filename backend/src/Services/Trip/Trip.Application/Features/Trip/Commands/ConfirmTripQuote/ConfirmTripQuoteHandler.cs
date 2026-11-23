using BuildingBlocks.SharedKernel.Exceptions;
using Trip.Application.Abstractions.Data;
using Trip.Application.Abstractions.Messaging;
using Trip.Domain.Errors;

namespace Trip.Application.Features.Trip.Commands.ConfirmTripQuote;

public sealed class ConfirmTripQuoteHandler : ICommandHandler<ConfirmTripQuoteCommand, ConfirmTripQuoteResult>
{
    private readonly ITripRepository _tripRepository;

    public ConfirmTripQuoteHandler(ITripRepository tripRepository)
    {
        _tripRepository = tripRepository;
    }

    public async Task<ConfirmTripQuoteResult> HandleAsync(
        ConfirmTripQuoteCommand command,
        CancellationToken cancellationToken = default)
    {
        var trip = await _tripRepository.GetByIdAsync(command.TripId, cancellationToken);
        if (trip is null)
        {
            throw new AppException(TripErrors.NotFound);
        }

        try
        {
            trip.ConfirmQuote();
        }
        catch (InvalidOperationException)
        {
            throw new AppException(TripErrors.InvalidStatusTransition);
        }

        await _tripRepository.SaveChangesAsync(cancellationToken);

        return new ConfirmTripQuoteResult(
            trip.Id,
            trip.Status.ToString(),
            trip.QuoteConfirmedAt!.Value,
            trip.UpdatedAt
        );
    }
}

