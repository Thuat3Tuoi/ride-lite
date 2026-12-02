using BuildingBlocks.SharedKernel.Exceptions;
using BuildingBlocks.SharedKernel.Retry;
using Trip.Application.Abstractions.Data;
using Trip.Application.Abstractions.Messaging;
using Trip.Application.Abstractions.Payment;
using Trip.Domain.Enumerators;
using Trip.Domain.Errors;

namespace Trip.Application.Features.Trip.Commands.RetryTripPayment;

public sealed class RetryTripPaymentHandler(ITripReader tripReader, ITripWriter tripWriter)
    : ICommandHandler<RetryTripPaymentCommand, RetryTripPaymentResult>
{
    public async Task<RetryTripPaymentResult> HandleAsync(
        RetryTripPaymentCommand command,
        CancellationToken cancellationToken = default)
    {
        var trip = await tripReader.GetByIdAsync(command.TripId, cancellationToken);
        if (trip is null)
        {
            throw new AppException(TripErrors.NotFound);
        }

        if (trip.Status == TripStatus.PAYMENT_PENDING && trip.PaymentAttemptId is Guid attemptId)
        {
            if (trip.CheckoutRetry?.Status != RetryStatus.Succeeded)
            {
                await tripWriter.RequeuePaymentRequestAsync(attemptId, cancellationToken);
            }
        }
        else
        {
            try
            {
                trip.RetryPayment();
            }
            catch (InvalidOperationException)
            {
                throw new AppException(TripErrors.InvalidStatusTransition);
            }

            await tripWriter.SaveChangesAsync(cancellationToken);
        }

        var checkout = TripCheckout.FromTrip(trip);

        return new RetryTripPaymentResult(
            trip.Id,
            trip.Status.ToString(),
            trip.UpdatedAt,
            checkout?.PaymentId,
            checkout?.CheckoutUrl
        );
    }
}

