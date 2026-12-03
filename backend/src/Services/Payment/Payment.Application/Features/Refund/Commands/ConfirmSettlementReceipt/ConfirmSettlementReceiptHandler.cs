using BuildingBlocks.SharedKernel.Exceptions;
using Payment.Application.Abstractions.Data;
using Payment.Application.Abstractions.Messaging;
using Payment.Application.Features.Refund.Commands.CompleteRefund;
using Payment.Domain.Enumerators;
using Payment.Domain.Errors;

namespace Payment.Application.Features.Refund.Commands.ConfirmSettlementReceipt;

public sealed class ConfirmSettlementReceiptHandler(IRefundRepository refunds)
    : ICommandHandler<ConfirmSettlementReceiptCommand, CompleteRefundResult>
{
    public async Task<CompleteRefundResult> HandleAsync(
        ConfirmSettlementReceiptCommand command, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(command.ReceiptReference) || command.ReceiptReference.Length > 128
            || string.IsNullOrWhiteSpace(command.InvoiceNumber) || string.IsNullOrWhiteSpace(command.OperatorSubject)
            || command.Amount <= 0 || command.Currency != "VND")
        {
            throw new AppException(PaymentErrors.InvalidParameters);
        }

        var refund = await refunds.GetByIdAsync(command.RefundId, cancellationToken)
            ?? throw new AppException(PaymentErrors.RefundNotFound);
        var reference = command.ReceiptReference.Trim();
        if (refund.Payment is not { Status: PaymentStatus.Succeeded, ProviderCode: PaymentMethodCodes.SePayProvider } payment
            || !PaymentMethodCodes.IsOnline(payment.PaymentMethod) || payment.InvoiceNumber != command.InvoiceNumber
            || refund.Amount != command.Amount || reference == payment.InvoiceNumber || reference == payment.ProviderOrderId
            || reference == payment.ProviderTransactionId || reference == payment.ProviderTransactionRecordId)
        {
            throw new AppException(PaymentErrors.RefundReceiptMismatch);
        }

        if (refund.Status == RefundStatus.Succeeded && refund.ConfirmationSource == RefundConfirmationSource.OperatorSettlementReceipt
            && refund.ProviderRefundId == reference)
        {
            return CompleteRefundResult.FromRefund(refund);
        }
        if (refund.Status != RefundStatus.Processing)
        {
            throw new AppException(PaymentErrors.InvalidRefundState);
        }

        refund.MarkSucceeded(reference, RefundConfirmationSource.OperatorSettlementReceipt, command.OperatorSubject);
        await refunds.SaveSettlementAsync(refund, cancellationToken);
        return CompleteRefundResult.FromRefund(refund);
    }
}
