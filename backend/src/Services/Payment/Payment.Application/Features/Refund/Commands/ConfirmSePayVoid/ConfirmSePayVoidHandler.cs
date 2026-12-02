using BuildingBlocks.SharedKernel.Exceptions;
using Payment.Application.Abstractions.Data;
using Payment.Application.Abstractions.Messaging;
using Payment.Application.Features.Checkout;
using Payment.Application.Features.Refund.Commands.CompleteRefund;
using Payment.Domain.Enumerators;
using Payment.Domain.Errors;
using PaymentEntity = Payment.Domain.Entities.Payment;

namespace Payment.Application.Features.Refund.Commands.ConfirmSePayVoid;

public sealed class ConfirmSePayVoidHandler(IRefundRepository refunds, ISePayOrderReader orders)
    : ICommandHandler<ConfirmSePayVoidCommand, CompleteRefundResult>
{
    public async Task<CompleteRefundResult> HandleAsync(
        ConfirmSePayVoidCommand command, CancellationToken cancellationToken = default)
    {
        var refund = await refunds.GetByIdAsync(command.RefundId, cancellationToken)
            ?? throw new AppException(PaymentErrors.RefundNotFound);

        if (refund.Status == RefundStatus.Succeeded && refund.ConfirmationSource == RefundConfirmationSource.SePayCardVoid)
        {
            return CompleteRefundResult.FromRefund(refund);
        }

        if (refund.Status != RefundStatus.Processing)
        {
            throw new AppException(PaymentErrors.InvalidRefundState);
        }

        if (refund.Payment is not { Status: PaymentStatus.Succeeded, ProviderCode: PaymentMethodCodes.SePayProvider,
                PaymentMethod: PaymentMethodCodes.Card, InvoiceNumber: { } invoice } payment
            || payment.Amount != refund.Amount)
        {
            throw new AppException(PaymentErrors.RefundVoidNotEligible);
        }

        var order = await orders.GetOrderAsync(payment.ProviderOrderId ?? invoice, cancellationToken);
        var reversal = FindConfirmedReversal(order, payment, invoice)
            ?? throw new AppException(PaymentErrors.RefundProviderEvidenceRequired);

        refund.MarkSucceeded(reversal.Id!, RefundConfirmationSource.SePayCardVoid,
            command.OperatorSubject, reversal.TransactionStatus);
        await refunds.SaveSettlementAsync(refund, cancellationToken);
        return CompleteRefundResult.FromRefund(refund);
    }

    private static SePayTransaction? FindConfirmedReversal(SePayOrder? order, PaymentEntity payment, string invoice)
    {
        if (order?.OrderInvoiceNumber != invoice || order.OrderCurrency != "VND" || order.OrderAmount != payment.Amount
            || (payment.ProviderOrderId is { } orderId && orderId != order.OrderId)
            || order.Transactions is not { } transactions)
        {
            return null;
        }

        var charges = transactions.Where(transaction =>
                transaction is { TransactionType: "PAYMENT", TransactionStatus: "APPROVED" or "VOIDED" })
            .Take(2).ToArray();
        if (charges.Length != 1 || !MatchesOriginal(charges[0], payment))
        {
            return null;
        }

        var reversals = transactions.Where(transaction => transaction is
                { TransactionType: "VOID", TransactionStatus: "APPROVED", PaymentMethod: PaymentMethodCodes.Card,
                    TransactionCurrency: "VND", Id: { Length: > 0 and <= 128 } reversalId }
                && !string.IsNullOrWhiteSpace(reversalId) && reversalId != charges[0].Id
                && (transaction.TransactionAmount == payment.Amount || transaction.TransactionAmount == -payment.Amount))
            .Take(2).ToArray();
        return reversals.Length == 1 ? reversals[0] : null;
    }

    private static bool MatchesOriginal(SePayTransaction charge, PaymentEntity payment) =>
        charge.PaymentMethod == payment.PaymentMethod && charge.TransactionCurrency == "VND"
        && charge.TransactionAmount == payment.Amount
        && (payment.ProviderTransactionRecordId is { } recordId
            ? recordId == charge.Id
            : payment.ProviderTransactionId is { } transactionId && transactionId == (charge.TransactionId ?? charge.Id));
}
