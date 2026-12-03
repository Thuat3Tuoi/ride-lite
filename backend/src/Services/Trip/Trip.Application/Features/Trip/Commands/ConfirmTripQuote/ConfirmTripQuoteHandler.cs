using BuildingBlocks.SharedKernel.Exceptions;
using Trip.Application.Abstractions.Data;
using Trip.Application.Abstractions.Messaging;
using Trip.Application.Abstractions.Pricing;
using Trip.Domain.Enumerators;
using Trip.Domain.Errors;

namespace Trip.Application.Features.Trip.Commands.ConfirmTripQuote;

public sealed class ConfirmTripQuoteHandler : ICommandHandler<ConfirmTripQuoteCommand, ConfirmTripQuoteResult>
{
    private readonly ITripReader _tripReader;
    private readonly ITripWriter _tripWriter;
    private readonly ITripMatchingClient _matchingClient;

    public ConfirmTripQuoteHandler(ITripReader tripReader, ITripWriter tripWriter, ITripMatchingClient matchingClient)
    {
        _tripReader = tripReader;
        _tripWriter = tripWriter;
        _matchingClient = matchingClient;
    }

    public async Task<ConfirmTripQuoteResult> HandleAsync(
        ConfirmTripQuoteCommand command,
        CancellationToken cancellationToken = default)
    {
        var trip = await _tripReader.GetByIdAsync(command.TripId, cancellationToken);
        if (trip is null)
        {
            throw new AppException(TripErrors.NotFound);
        }

        if (trip.Status == TripStatus.REQUESTED && trip.Cost is null)
        {
            throw new AppException(TripErrors.QuotePending);
        }

        if (trip.Status is not (TripStatus.SEARCHING_DRIVER or TripStatus.NO_DRIVER_FOUND))
        {
            try
            {
                trip.ConfirmQuote();
            }
            catch (InvalidOperationException)
            {
                throw new AppException(TripErrors.InvalidStatusTransition);
            }

            await _tripWriter.SaveChangesAsync(cancellationToken);
        }

        if (trip.Status == TripStatus.SEARCHING_DRIVER)
        {
            await _matchingClient.StartMatchingAsync(trip, _tripWriter, cancellationToken);
            await _tripWriter.ReloadAsync(trip, cancellationToken);
        }

        return new ConfirmTripQuoteResult(
            trip.Id,
            trip.Status.ToString(),
            trip.QuoteConfirmedAt!.Value,
            trip.UpdatedAt,
            trip.Cost!.Value,
            trip.PricingMethod
        );
    }
}

