using BuildingBlocks.SharedKernel.Exceptions;
using Trip.Application.Abstractions.Data;
using Trip.Application.Abstractions.Messaging;
using Trip.Application.Abstractions.Payment;
using Trip.Domain.Enumerators;
using Trip.Domain.Errors;

namespace Trip.Application.Features.Trip.Commands.DropOffTrip;

public sealed class DropOffTripHandler(
    ITripReader tripReader,
    ITripWriter tripWriter,
    ITripPaymentClient paymentClient
) : ICommandHandler<DropOffTripCommand, DropOffTripResult>
{
    public async Task<DropOffTripResult> HandleAsync(
        DropOffTripCommand command,
        CancellationToken cancellationToken = default)
    {
        var method = TripPaymentMethods.Normalize(command.PaymentMethod);
        if (method == string.Empty)
        {
            throw new AppException(TripErrors.InvalidPaymentMethod);
        }

        var trip = await tripReader.GetByIdAsync(command.TripId, cancellationToken)
            ?? throw new AppException(TripErrors.NotFound);

        if (trip.DroppedOffAt is null)
        {
            if (trip.Status != TripStatus.IN_PROGRESS)
            {
                throw new AppException(TripErrors.InvalidStatusTransition);
            }

            if (method is not null)
            {
                try
                {
                    if (!await paymentClient.IsMethodAvailableAsync(method, cancellationToken))
                    {
                        throw new AppException(TripErrors.InvalidPaymentMethod);
                    }
                }
                catch (AppException exception) when (exception.Error == TripErrors.PaymentServiceUnavailable)
                {
                    // Payment will validate the saved selection when it becomes available.
                }
            }

            trip.DropOff(method ?? TripPaymentMethods.Cash);

            // The checkout request is written to the outbox with the trip transition.
            await tripWriter.SaveChangesAsync(cancellationToken);
        }
        else if (method is not null && trip.PaymentMethod is not null && method != trip.PaymentMethod)
        {
            throw new AppException(TripErrors.PaymentCheckoutConflict);
        }

        var checkout = TripCheckout.FromTrip(trip);

        return new DropOffTripResult(
            trip.Id,
            trip.Status.ToString(),
            trip.DroppedOffAt!.Value,
            trip.UpdatedAt,
            checkout?.PaymentId,
            checkout?.CheckoutUrl
        );
    }
}

