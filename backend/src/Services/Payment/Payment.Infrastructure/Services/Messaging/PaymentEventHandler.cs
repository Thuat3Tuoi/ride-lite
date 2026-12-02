using BuildingBlocks.SharedKernel.Exceptions;
using Microsoft.EntityFrameworkCore;
using Payment.Application.Abstractions.Data;
using Payment.Application.Features.Payment.Commands.CreatePayment;
using Payment.Domain.Entities;
using Payment.Domain.Enumerators;
using Payment.Domain.Errors;
using Payment.Infrastructure.Data.DataContext;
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
        var payment = await db.Payments.AsNoTracking().SingleAsync(row => row.Id == request.PaymentId, cancellationToken);
        if (request.CompensationId == Guid.Empty || payment.TripId != message.TripId
            || payment.Status != PaymentStatus.Succeeded || !payment.IsTripCheckout || payment.Amount != request.Amount)
        {
            throw new InvalidOperationException("Compensation does not match the collected payment.");
        }

        var key = CompensationRefund.RefundKey(request.CompensationId);
        var existing = await refunds.GetByIdempotencyKeyAsync(key, cancellationToken);
        if (existing is not null)
        {
            if (existing.PaymentId != payment.Id || existing.Amount != request.Amount)
            {
                throw new InvalidOperationException("Compensation already references a different refund.");
            }
            return;
        }

        var refund = Refund.Create(payment.Id, request.Amount, key, "Trip compensation");
        await refunds.CreateAsync(refund, cancellationToken);
        db.Outbox.Add(OutboxMessage.Create(RideEventNames.CompensationRefundOpened, message.TripId,
            new CompensationRefund(request.CompensationId, payment.Id, refund.Id, refund.Amount)));
    }
}
