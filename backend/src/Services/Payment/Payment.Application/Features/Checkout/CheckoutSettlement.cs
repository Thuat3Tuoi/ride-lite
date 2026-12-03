using System.Globalization;
using BuildingBlocks.SharedKernel.Exceptions;
using Payment.Application.Abstractions.Data;
using Payment.Domain.Enumerators;
using Payment.Domain.Errors;
using PaymentEntity = Payment.Domain.Entities.Payment;

namespace Payment.Application.Features.Checkout;

public sealed class CheckoutSettlement(IPaymentRepository payments, TripPaymentSynchronization synchronization)
{
    public async Task<PaymentEntity> ConfirmCashAsync(long paymentId, CancellationToken cancellationToken)
    {
        var payment = await payments.GetByIdAsync(paymentId, cancellationToken)
            ?? throw new AppException(PaymentErrors.NotFound);

        if (!payment.IsTripCheckout || payment.InvoiceNumber is not null || payment.PaymentMethod != PaymentMethodCodes.Cash)
        {
            throw new AppException(PaymentErrors.CheckoutConfirmationRequired);
        }

        var receipt = "CASH-" + payment.Id.ToString(CultureInfo.InvariantCulture);
        await SettleAsync(payment, receipt, cancellationToken);
        return payment;
    }

    public async Task ConfirmSePayAsync(
        string invoiceNumber,
        string transactionId,
        string? paymentMethod,
        decimal orderAmount,
        decimal transactionAmount,
        string? providerOrderId,
        string? transactionRecordId,
        CancellationToken cancellationToken)
    {
        var payment = await payments.GetByInvoiceNumberAsync(invoiceNumber, cancellationToken)
            ?? throw new AppException(PaymentErrors.NotFound);

        if (payment.ProviderCode == PaymentMethodCodes.SePayV2Provider)
        {
            throw new AppException(PaymentErrors.CheckoutConfirmationRequired);
        }

        if (PaymentMethodCodes.IsOnline(payment.PaymentMethod) && payment.PaymentMethod != paymentMethod)
        {
            throw new AppException(PaymentErrors.InvalidParameters);
        }

        if (payment.Amount != orderAmount || payment.Amount != transactionAmount)
        {
            throw new AppException(PaymentErrors.InvalidAmount);
        }

        if (payment.Status is PaymentStatus.Pending or PaymentStatus.Processing)
        {
            payment.RecordSePayReferences(providerOrderId, transactionRecordId);
        }
        else
        {
            var differentOrder = payment.ProviderOrderId is not null && providerOrderId is not null
                && payment.ProviderOrderId != providerOrderId;
            var differentTransaction = payment.ProviderTransactionRecordId is not null && transactionRecordId is not null
                && payment.ProviderTransactionRecordId != transactionRecordId;
            if (differentOrder || differentTransaction)
            {
                throw new AppException(PaymentErrors.InvalidCheckoutState);
            }
        }

        await SettleAsync(payment, transactionId, cancellationToken);
    }

    public async Task ConfirmSePayV2Async(PaymentEntity payment, Guid transactionId, CancellationToken cancellationToken)
    {
        var receipt = transactionId.ToString();
        if (payment.Status is PaymentStatus.Pending or PaymentStatus.Processing)
        {
            payment.RecordSePayReferences(payment.ProviderOrderId, receipt);
        }

        await SettleAsync(payment, receipt, cancellationToken);
    }

    private async Task SettleAsync(PaymentEntity payment, string receipt, CancellationToken cancellationToken)
    {
        if (payment.Status is PaymentStatus.Pending or PaymentStatus.Processing)
        {
            payment.MarkSucceeded(receipt);
            await payments.SaveSettlementAsync(payment, cancellationToken);
        }
        else if (payment.Status != PaymentStatus.Succeeded || payment.ProviderTransactionId != receipt)
        {
            throw new AppException(PaymentErrors.InvalidCheckoutState);
        }

        await synchronization.ProcessAsync(payment.Id, cancellationToken);
    }
}
