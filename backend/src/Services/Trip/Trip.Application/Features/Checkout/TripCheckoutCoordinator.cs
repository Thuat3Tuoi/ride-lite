using BuildingBlocks.SharedKernel.Exceptions;
using BuildingBlocks.SharedKernel.Retry;
using Trip.Application.Abstractions.Data;
using Trip.Application.Abstractions.Payment;
using Trip.Domain.Enumerators;
using Trip.Domain.Errors;
using TripEntity = Trip.Domain.Entities.Trip;

namespace Trip.Application.Features.Checkout;

public sealed class TripCheckoutCoordinator(
    ITripRepository trips, ITripPaymentClient payments, RetryExecutor executor)
{
    public async Task<bool> ProcessAsync(TripEntity trip, CancellationToken cancellationToken)
    {
        if (trip.CheckoutRetry is not { } job || trip.PaymentAttemptId is not Guid attemptId)
        {
            return false;
        }

        return await executor.TryRunAsync(job, trips.SaveCheckoutRetryAsync, async token =>
        {
            var checkout = trip.Status is TripStatus.PAID or TripStatus.COMPLETED && trip.PaymentId is long paidId
                ? new TripCheckout(paidId, false)
                : await payments.StartCheckoutAsync(trip.Id, trip.PaymentMethod!, trip.Cost, attemptId, token);
            job.RecordCheckout(checkout.PaymentId, checkout.AwaitingPayment);
        }, TripErrors.PaymentServiceUnavailable, cancellationToken);
    }

    public async Task<TripCheckout?> GetOrStartAsync(
        TripEntity trip, bool restartExhausted, CancellationToken cancellationToken)
    {
        if (trip.Status != TripStatus.PAYMENT_PENDING || trip.CheckoutRetry is not { } job)
        {
            return null;
        }

        if (restartExhausted && job.Status == RetryStatus.Exhausted)
        {
            job.Restart();
            if (!await trips.SaveCheckoutRetryAsync(cancellationToken))
            {
                throw new AppException(TripErrors.PaymentServiceUnavailable);
            }
        }

        var previousStatus = job.Status;
        var saved = await ProcessAsync(trip, cancellationToken);

        if ((saved || previousStatus == RetryStatus.Succeeded)
            && job.Status == RetryStatus.Succeeded && job.CheckoutPaymentId is long paymentId)
        {
            return new TripCheckout(paymentId, job.AwaitingPayment);
        }

        if ((saved || previousStatus == RetryStatus.Rejected) && job.Status == RetryStatus.Rejected)
        {
            throw new AppException(job.LastErrorCode == TripErrors.PaymentCheckoutConflict.Code
                ? TripErrors.PaymentCheckoutConflict : TripErrors.PaymentCheckoutRejected);
        }

        throw new AppException(TripErrors.PaymentServiceUnavailable);
    }
}
