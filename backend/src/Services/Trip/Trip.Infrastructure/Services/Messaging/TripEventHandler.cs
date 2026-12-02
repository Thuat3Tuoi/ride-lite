using BuildingBlocks.SharedKernel.Retry;
using Microsoft.EntityFrameworkCore;
using RideLite.Messaging;
using Trip.Application.Abstractions.Messaging;
using Trip.Application.Features.Trip.Commands.AcceptTripDriver;
using Trip.Application.Features.Trip.Commands.MarkTripPaid;
using Trip.Domain.Enumerators;
using Trip.Domain.Errors;
using Trip.Infrastructure.Data.DataContext;
using TripEntity = Trip.Domain.Entities.Trip;

namespace Trip.Infrastructure.Services.Messaging;

public sealed class TripEventHandler(
    ApplicationDbContext db,
    ICommandHandler<AcceptTripDriverCommand, AcceptTripDriverResult> accept,
    ICommandHandler<MarkTripPaidCommand, MarkTripPaidResult> markPaid) : IRideEventHandler
{
    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        switch (message.Name)
        {
            case RideEventNames.TripAccepted:
                var accepted = message.Read<DriverAssigned>();
                var trip = await db.Trips.SingleAsync(row => row.Id == message.TripId, cancellationToken);
                if (trip.DriverId == accepted.DriverId)
                {
                    return;
                }

                if (trip.Status != TripStatus.SEARCHING_DRIVER)
                {
                    throw new InvalidOperationException("Trip is not waiting for this driver.");
                }

                await accept.HandleAsync(new AcceptTripDriverCommand(message.TripId, accepted.DriverId), cancellationToken);
                break;
            case RideEventNames.PaymentSettled:
                var payment = message.Read<PaymentSettled>();
                var fare = await db.Trips.Where(row => row.Id == message.TripId).Select(row => row.Cost).SingleAsync(cancellationToken);
                if (payment.Amount != fare)
                {
                    throw new InvalidOperationException("Payment amount differs from the trip fare.");
                }

                await markPaid.HandleAsync(new MarkTripPaidCommand(message.TripId, payment.PaymentId), cancellationToken);
                break;
            case RideEventNames.PaymentCheckoutOpened:
                var opened = message.Read<PaymentCheckoutOpened>();
                var pending = await FindPendingCheckoutAsync(message.TripId, opened.AttemptId, cancellationToken);
                pending?.CheckoutRetry!.RecordCheckout(opened.PaymentId, opened.AwaitingPayment);
                break;
            case RideEventNames.PaymentCheckoutRejected:
                var rejected = message.Read<PaymentCheckoutRejected>();
                var failed = await FindPendingCheckoutAsync(message.TripId, rejected.AttemptId, cancellationToken);
                if (failed is not null)
                {
                    failed.MarkPaymentFailed(rejected.Reason);
                    failed.CheckoutRetry!.RejectCheckout((rejected.Conflict
                        ? TripErrors.PaymentCheckoutConflict : TripErrors.PaymentCheckoutRejected).Code);
                }
                break;
            case RideEventNames.CompensationRefundOpened:
            case RideEventNames.CompensationRefundSettled:
                var refund = message.Read<CompensationRefund>();
                var compensation = await db.Compensations.SingleAsync(row => row.TripId == message.TripId, cancellationToken);
                if (compensation.Id != refund.CompensationId || compensation.PaymentId != refund.PaymentId
                    || compensation.Amount != refund.Amount)
                {
                    throw new InvalidOperationException("Refund does not match the trip compensation.");
                }

                compensation.RecordRefund(refund.RefundId, message.Name == RideEventNames.CompensationRefundSettled);
                break;
            default:
                throw new InvalidOperationException("Unexpected Trip event.");
        }
    }

    private Task<TripEntity?> FindPendingCheckoutAsync(long tripId, Guid attemptId, CancellationToken cancellationToken) =>
        db.Trips.Include(trip => trip.CheckoutRetry)
            .SingleOrDefaultAsync(trip => trip.Id == tripId && trip.PaymentAttemptId == attemptId
                && trip.Status == TripStatus.PAYMENT_PENDING && trip.CheckoutRetry != null
                && trip.CheckoutRetry.Status != RetryStatus.Succeeded, cancellationToken);
}
