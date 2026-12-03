using BuildingBlocks.SharedKernel.Exceptions;
using Trip.Application.Abstractions.Data;
using Trip.Application.Abstractions.Messaging;
using Trip.Application.Abstractions.Pricing;
using Trip.Domain.Enumerators;
using Trip.Domain.Errors;

namespace Trip.Application.Features.Trip.Commands.RetryTripQuote;

public sealed class RetryTripQuoteHandler(ITripReader tripReader, ITripWriter tripWriter, IPricingService pricing)
    : ICommandHandler<RetryTripQuoteCommand, RetryTripQuoteResult>
{
    public async Task<RetryTripQuoteResult> HandleAsync(
        RetryTripQuoteCommand command, CancellationToken cancellationToken = default)
    {
        var trip = await tripReader.GetByIdAsync(command.TripId, cancellationToken)
            ?? throw new AppException(TripErrors.NotFound);

        if (trip.Status != TripStatus.REQUESTED)
        {
            throw new AppException(TripErrors.InvalidStatusTransition);
        }

        if (trip.Cost is decimal savedCost)
        {
            return new RetryTripQuoteResult(trip.Id, savedCost, trip.PricingMethod, trip.Status.ToString());
        }

        var fare = await pricing.CalculateFareAsync(trip, tripWriter, cancellationToken);
        trip.RecordQuote(fare.Amount, fare.PricingMethod);
        await tripWriter.SaveChangesAsync(cancellationToken);

        return new RetryTripQuoteResult(trip.Id, fare.Amount, fare.PricingMethod, trip.Status.ToString());
    }
}
