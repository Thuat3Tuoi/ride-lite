using Microsoft.EntityFrameworkCore;
using Payment.Domain.Entities;
using Payment.Domain.Enumerators;
using Payment.Infrastructure.Data.DataContext;
using RideLite.Messaging;
using PaymentEntity = Payment.Domain.Entities.Payment;

namespace Payment.Infrastructure.Data.Repositories;

internal static class CompensationRefunds
{
    internal static async Task<PaymentEntity> LockPaymentAsync(ApplicationDbContext db, long paymentId, CancellationToken cancellationToken)
    {
        // Read under the payment lock even when the caller already loaded a payment with the refund.
        var payments = db.Database.IsNpgsql()
            ? db.Payments.FromSqlInterpolated($"""SELECT * FROM payments WHERE "Id" = {paymentId} FOR UPDATE""")
            : db.Payments;

        var payment = await payments.SingleAsync(row => row.Id == paymentId, cancellationToken);
        await db.Entry(payment).ReloadAsync(cancellationToken);
        return payment;
    }

    internal static Task<List<Refund>> LockRefundsAsync(ApplicationDbContext db, long paymentId, CancellationToken cancellationToken)
    {
        // The broker uses a serializable snapshot. Locking these rows detects a concurrent refund
        // update that committed while the Saga was waiting for the payment lock.
        var refunds = db.Database.IsNpgsql()
            ? db.Refunds.FromSqlInterpolated($"""SELECT * FROM refunds WHERE "PaymentId" = {paymentId} FOR UPDATE""")
            : db.Refunds.Where(refund => refund.PaymentId == paymentId);

        return refunds.AsNoTracking().ToListAsync(cancellationToken);
    }

    internal static async Task RecordResultAsync(ApplicationDbContext db, PaymentEntity payment, Refund refund,
        CancellationToken cancellationToken)
    {
        // Older Saga refunds encoded the association only in their idempotency key.
        var compensationId = payment.CompensationId;
        if (compensationId is null && CompensationRefund.TryGetCompensationId(refund.IdempotencyKey, out var legacyId))
        {
            compensationId = legacyId;
            payment.LinkCompensation(legacyId);
        }

        if (compensationId is not Guid id)
        {
            return;
        }

        var related = await db.Refunds.AsNoTracking().Where(row => row.PaymentId == payment.Id).ToListAsync(cancellationToken);
        RecordProgress(db, payment, id, related, publishOpened: false);
        await db.SaveChangesAsync(cancellationToken);
    }

    internal static void RecordProgress(ApplicationDbContext db, PaymentEntity payment, Guid id,
        List<Refund> refunds, bool publishOpened)
    {
        var succeeded = refunds.Where(refund => refund.Status == RefundStatus.Succeeded).Sum(refund => refund.Amount);
        var reserved = refunds.Where(refund => refund.Status != RefundStatus.Failed).Sum(refund => refund.Amount);
        var settled = succeeded == payment.Amount;
        var failed = reserved < payment.Amount
            ? refunds.Where(refund => refund.Status == RefundStatus.Failed).MaxBy(refund => refund.Id)
            : null;
        if (!settled && failed is null && !publishOpened)
        {
            return;
        }

        var refund = failed ?? refunds.Where(refund => refund.Status != RefundStatus.Failed)
            .OrderByDescending(refund => !settled && refund.Status != RefundStatus.Succeeded)
            .ThenByDescending(refund => refund.Id)
            .First();
        var eventName = settled ? RideEventNames.CompensationRefundSettled
            : failed is not null ? RideEventNames.CompensationRefundFailed : RideEventNames.CompensationRefundOpened;
        db.Outbox.Add(OutboxMessage.Create(eventName, payment.TripId,
            new CompensationRefund(id, payment.Id, refund.Id, payment.Amount)));
    }
}
