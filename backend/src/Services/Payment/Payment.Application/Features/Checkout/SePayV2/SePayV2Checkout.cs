using System.Globalization;
using BuildingBlocks.SharedKernel.Exceptions;
using Payment.Application.Abstractions.Data;
using Payment.Domain.Enumerators;
using Payment.Domain.Errors;
using PaymentEntity = Payment.Domain.Entities.Payment;

namespace Payment.Application.Features.Checkout.SePayV2;

public sealed class SePayV2Checkout(ISePayV2Client client, IPaymentRepository payments, CheckoutSettlement settlement)
{
    public async Task<string> GetQrUrlAsync(PaymentEntity payment, CancellationToken cancellationToken)
    {
        if (payment.SePayBankAccountId is not { } bankAccount || payment.InvoiceNumber is not { } code)
        {
            throw new AppException(PaymentErrors.InvalidCheckoutState);
        }

        if (payment.SePayQrUrl is { } existingUrl)
        {
            return existingUrl;
        }

        var order = await client.OpenOrderAsync(bankAccount, code, (long)payment.Amount, cancellationToken);
        var va = order.VaNumber ?? order.Va?.FirstOrDefault()?.VaNumber;
        if (order.Id == Guid.Empty || order.OrderCode != code || order.Amount != payment.Amount
            || order.Status != "Pending" || string.IsNullOrWhiteSpace(va) || va.Length > 64)
        {
            throw new AppException(PaymentErrors.InvalidCheckoutState);
        }

        var bankName = order.BankName;
        if (string.IsNullOrWhiteSpace(bankName))
        {
            throw new AppException(PaymentErrors.CheckoutUnavailable);
        }
        var amount = order.Amount.ToString(CultureInfo.InvariantCulture);
        var url = $"https://vietqr.app/img?acc={Uri.EscapeDataString(va)}&bank={Uri.EscapeDataString(bankName)}&amount={amount}";
        if (order.QrCodeUrl is { Length: <= 1024 } qrUrl && Uri.TryCreate(qrUrl, UriKind.Absolute, out var qr)
            && qr.Scheme == Uri.UriSchemeHttps && qr.Host.Equals("vietqr.app", StringComparison.OrdinalIgnoreCase))
        {
            url = qrUrl;
        }

        payment.RecordSePayV2Order(order.Id.ToString(), va, url);
        await payments.SaveChangesAsync(cancellationToken);
        return url;
    }

    public async Task ConfirmIncomingAsync(Guid bankAccount, string va, string reference, decimal amount,
        CancellationToken cancellationToken)
    {
        var payment = await payments.GetBySePayVirtualAccountAsync(bankAccount, va, cancellationToken);
        if (payment is null)
        {
            return;
        }
        if (payment.Amount != amount || !Guid.TryParse(payment.ProviderOrderId, out var orderId))
        {
            throw new AppException(PaymentErrors.InvalidAmount);
        }

        var transactions = await client.FindIncomingAsync(bankAccount, reference, cancellationToken);
        var matches = transactions.Where(transaction => transaction.Id != Guid.Empty
            && transaction.BankAccountId == bankAccount && transaction.Va == va
            && transaction.ReferenceNumber == reference && transaction.TransferType == "in"
            && transaction.AmountIn == amount).Take(2).ToArray();
        if (matches.Length != 1)
        {
            throw new AppException(PaymentErrors.CheckoutUnavailable);
        }

        var order = await client.GetOrderAsync(bankAccount, orderId, cancellationToken);
        if (order.Id != orderId || order.OrderCode != payment.InvoiceNumber || order.Status != "Paid"
            || order.PaidAmount != amount || order.Amount != amount || order.Va?.Any(item => item.VaNumber == va) != true)
        {
            throw new AppException(PaymentErrors.CheckoutUnavailable);
        }

        await settlement.ConfirmSePayV2Async(payment, matches[0].Id, cancellationToken);
    }
}
