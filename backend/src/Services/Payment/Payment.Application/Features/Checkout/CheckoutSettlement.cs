using System.Globalization;
using BuildingBlocks.SharedKernel.Exceptions;
using Payment.Application.Abstractions.Data;
using Payment.Domain.Enumerators;
using Payment.Domain.Errors;
using PaymentEntity = Payment.Domain.Entities.Payment;

namespace Payment.Application.Features.Checkout;

public sealed class CheckoutSettlement(IPaymentRepository payments, IPaymentTripClient trips)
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
        CancellationToken cancellationToken)
    {
        var payment = await payments.GetByInvoiceNumberAsync(invoiceNumber, cancellationToken)
            ?? throw new AppException(PaymentErrors.NotFound);

        if (PaymentMethodCodes.IsOnline(payment.PaymentMethod) && payment.PaymentMethod != paymentMethod)
        {
            throw new AppException(PaymentErrors.InvalidParameters);
        }

        if (payment.Amount != orderAmount || payment.Amount != transactionAmount)
        {
            throw new AppException(PaymentErrors.InvalidAmount);
        }

        await SettleAsync(payment, transactionId, cancellationToken);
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

        // A retry can finish syncing the trip after the payment was already saved.
        await trips.MarkPaidAsync(payment.TripId, payment.Id, cancellationToken);
    }
}
