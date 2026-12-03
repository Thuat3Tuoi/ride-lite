using BuildingBlocks.SharedKernel.Retry;
using Microsoft.EntityFrameworkCore;
using RideLite.Messaging;
using Trip.Application.Abstractions.Data;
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
    ICommandHandler<MarkTripPaidCommand, MarkTripPaidResult> markPaid,
    ITripCompensationRepository compensations) : IRideEventHandler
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
                await HandlePaymentSettledAsync(message, cancellationToken);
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
            case RideEventNames.CompensationRefundFailed:
            case RideEventNames.CompensationRefundOpened:
            case RideEventNames.CompensationRefundSettled:
                var refund = message.Read<CompensationRefund>();
                var compensation = await db.Compensations.SingleAsync(row => row.TripId == message.TripId, cancellationToken);
                if (compensation.Id != refund.CompensationId || compensation.PaymentId != refund.PaymentId
                    || compensation.Amount != refund.Amount)
                {
                    throw new InvalidOperationException("Refund does not match the trip compensation.");
                }

                compensation.RecordRefund(refund.RefundId,
                    settled: message.Name == RideEventNames.CompensationRefundSettled,
                    failed: message.Name == RideEventNames.CompensationRefundFailed);
                break;
            default:
                throw new InvalidOperationException("Unexpected Trip event.");
        }
    }

    private async Task HandlePaymentSettledAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payment = message.Read<PaymentSettled>();
        var trip = await db.Trips.Where(row => row.Id == message.TripId)
            .Select(row => new { row.Cost, row.Status, row.PaymentId })
            .SingleAsync(cancellationToken);
        if (payment.PaymentId <= 0 || payment.Amount <= 0 || payment.Amount != trip.Cost)
        {
            throw new InvalidOperationException("Confirmed payment does not match the trip fare.");
        }

        if (trip is { Status: TripStatus.CANCELLED or TripStatus.NO_DRIVER_FOUND, PaymentId: null })
        {
            await compensations.RequestForRejectedPaymentAsync(
                message.TripId, payment.PaymentId, payment.Amount, cancellationToken);
            return;
        }

        await markPaid.HandleAsync(new MarkTripPaidCommand(message.TripId, payment.PaymentId), cancellationToken);
    }

    private Task<TripEntity?> FindPendingCheckoutAsync(long tripId, Guid attemptId, CancellationToken cancellationToken) =>
        db.Trips.Include(trip => trip.CheckoutRetry)
            .SingleOrDefaultAsync(trip => trip.Id == tripId && trip.PaymentAttemptId == attemptId
                && trip.Status == TripStatus.PAYMENT_PENDING && trip.CheckoutRetry != null
                && trip.CheckoutRetry.Status != RetryStatus.Succeeded, cancellationToken);
}
