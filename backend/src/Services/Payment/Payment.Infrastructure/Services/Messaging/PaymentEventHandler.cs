using BuildingBlocks.SharedKernel.Exceptions;
using Payment.Application.Abstractions.Data;
using Payment.Application.Features.Payment.Commands.CreatePayment;
using Payment.Domain.Entities;
using Payment.Domain.Enumerators;
using Payment.Domain.Errors;
using Payment.Infrastructure.Data.DataContext;
using Payment.Infrastructure.Data.Repositories;
using RideLite.Messaging;

namespace Payment.Infrastructure.Services.Messaging;

public sealed class PaymentEventHandler(
    ApplicationDbContext db, IRefundRepository refunds, CreatePaymentHandler checkout) : IRideEventHandler
{
    public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken) => message.Name switch
    {
        RideEventNames.TripPaymentRequested => OpenCheckoutAsync(message, cancellationToken),
        RideEventNames.CompensationRequested => OpenCompensationAsync(message, cancellationToken),
        _ => throw new InvalidOperationException("Unexpected Payment event.")
    };

    private async Task OpenCheckoutAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var request = message.Read<TripPaymentRequested>();
        try
        {
            var payment = await checkout.OpenTripCheckoutAsync(message.TripId, message.Id,
                request.PaymentMethod, request.Amount, cancellationToken);
            db.Outbox.Add(OutboxMessage.Create(RideEventNames.PaymentCheckoutOpened, message.TripId,
                new PaymentCheckoutOpened(message.Id, payment.Id,
                    payment.Status is PaymentStatus.Pending or PaymentStatus.Processing)));
        }
        catch (AppException exception) when (exception.Error == PaymentErrors.PaymentMethodUnsupported
            || exception.Error == PaymentErrors.CheckoutUnavailable || exception.Error == PaymentErrors.InvalidAmount
            || exception.Error == PaymentErrors.InvalidCheckoutState)
        {
            db.Outbox.Add(OutboxMessage.Create(RideEventNames.PaymentCheckoutRejected, message.TripId,
                new PaymentCheckoutRejected(message.Id, exception.Error == PaymentErrors.InvalidCheckoutState,
                    exception.Error.Message)));
        }
    }

    private async Task OpenCompensationAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var request = message.Read<CompensationRequested>();
        var payment = await CompensationRefunds.LockPaymentAsync(db, request.PaymentId, cancellationToken);
        if (request.CompensationId == Guid.Empty || payment.TripId != message.TripId
            || payment.Status != PaymentStatus.Succeeded || !payment.IsTripCheckout || payment.Amount != request.Amount)
        {
            throw new InvalidOperationException("Compensation does not match the collected payment.");
        }

        var related = await CompensationRefunds.LockRefundsAsync(db, payment.Id, cancellationToken);
        payment.LinkCompensation(request.CompensationId);
        var key = CompensationRefund.RefundKey(request.CompensationId);
        var reserved = related.Where(refund => refund.Status != RefundStatus.Failed).Sum(refund => refund.Amount);
        if (reserved < payment.Amount && related.All(refund => refund.IdempotencyKey != key))
        {
            var refund = Refund.Create(payment.Id, payment.Amount - reserved, key, "Trip compensation");
            await refunds.CreateAsync(refund, cancellationToken);
            related.Add(refund);
        }

        CompensationRefunds.RecordProgress(db, payment, request.CompensationId, related, publishOpened: true);
    }
}
