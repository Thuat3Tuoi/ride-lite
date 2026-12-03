using System.Security.Cryptography;
using System.Text;
using BuildingBlocks.SharedKernel.Exceptions;
using Payment.Application.Abstractions.Data;
using Payment.Application.Abstractions.Messaging;
using Payment.Application.Features.Checkout.SePayV2;
using Payment.Application.Features.Refund.Commands.CompleteRefund;
using Payment.Domain.Enumerators;
using Payment.Domain.Errors;

namespace Payment.Application.Features.Refund.Commands.ReconcileSePayV2Refund;

public sealed class ReconcileSePayV2RefundHandler(IRefundRepository refunds, ISePayV2Client client)
    : ICommandHandler<ReconcileSePayV2RefundCommand, CompleteRefundResult>
{
    private const RefundConfirmationSource Source = RefundConfirmationSource.SePayBankRefund;

    public async Task<CompleteRefundResult> HandleAsync(ReconcileSePayV2RefundCommand command,
        CancellationToken cancellationToken = default)
    {
        var refund = await refunds.GetByIdAsync(command.RefundId, cancellationToken)
            ?? throw new AppException(PaymentErrors.RefundNotFound);
        if (refund.ConfirmationSource == Source && refund.Status is RefundStatus.Succeeded or RefundStatus.Failed)
        {
            return CompleteRefundResult.FromRefund(refund);
        }
        if (refund.Status != RefundStatus.Processing
            || refund.Payment is not { ProviderCode: PaymentMethodCodes.SePayV2Provider, Status: PaymentStatus.Succeeded,
                SePayBankAccountId: { } bankAccount } payment
            || !Guid.TryParse(payment.ProviderOrderId, out var orderId)
            || !Guid.TryParse(payment.ProviderTransactionRecordId, out var transactionId)
            || refund.Amount != decimal.Truncate(refund.Amount) || refund.Amount > 999_999_999_999m)
        {
            throw new AppException(PaymentErrors.InvalidRefundState);
        }

        // Derive the provider key from the persisted refund key. Every replay uses the same key.
        var key = "ridelite-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(refund.IdempotencyKey)));
        var evidence = refund.ProviderRefundId is { } priorId
            ? await client.GetRefundAsync(bankAccount, priorId, cancellationToken)
            : await client.SubmitRefundAsync(bankAccount, orderId, transactionId, (long)refund.Amount, key, cancellationToken);

        if (evidence.OrderType != "va_order" || evidence.OrderId != orderId
            || evidence.TransactionId != transactionId || evidence.Currency != "VND" || evidence.Amount != refund.Amount
            || evidence.RefundId is not { Length: > 0 and <= 128 } id || string.IsNullOrWhiteSpace(id)
            || refund.ProviderRefundId is { } existingId && existingId != id
            || evidence.Status is not ("pending" or "succeeded" or "failed" or "rejected"))
        {
            throw new AppException(PaymentErrors.RefundProviderEvidenceRequired);
        }

        var operatorSubject = refund.ConfirmedBy ?? command.OperatorSubject;
        if (evidence.Status == "succeeded")
        {
            refund.MarkSucceeded(id, Source, operatorSubject, evidence.Status);
            await refunds.SaveSettlementAsync(refund, cancellationToken);
        }
        else
        {
            refund.RecordSePayRefundStatus(id, operatorSubject, evidence.Status);
            if (evidence.Status == "pending")
            {
                await refunds.SaveChangesAsync(cancellationToken);
            }
            else
            {
                refund.MarkFailed();
                await refunds.SaveFailureAsync(refund, cancellationToken);
            }
        }

        return CompleteRefundResult.FromRefund(refund);
    }
}
