using Microsoft.EntityFrameworkCore;
using Payment.Application.Abstractions.Data;
using Payment.Domain.Entities;
using Payment.Domain.Enumerators;
using Payment.Infrastructure.Data.DataContext;
using RideLite.Messaging;

namespace Payment.Infrastructure.Services.Messaging;

public sealed class PaymentEventHandler(ApplicationDbContext db, IRefundRepository refunds) : IRideEventHandler
{
    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        if (message.Name != RideEventNames.CompensationRequested)
        {
            throw new InvalidOperationException("Unexpected Payment event.");
        }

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
