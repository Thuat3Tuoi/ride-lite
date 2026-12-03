using System.Security.Cryptography;
using BuildingBlocks.SharedKernel.Exceptions;
using Payment.Domain.Errors;
using Payment.Domain.Enumerators;
using PaymentEntity = Payment.Domain.Entities.Payment;

namespace Payment.Application.Features.Checkout;

internal sealed class SePayV2PaymentMethod(Guid bankAccountId) : IPaymentMethod
{
    public string Code => PaymentMethodCodes.BankTransfer;
    public string Name => "QR ngân hàng";

    public bool IsAvailable(CheckoutOptions options) => options.SePayV2Enabled;

    public PaymentEntity CreateCheckout(long tripId, decimal amount, string? idempotencyKey)
    {
        if (amount <= 0 || amount > 999_999_999_999m || amount != decimal.Truncate(amount))
        {
            throw new AppException(PaymentErrors.InvalidAmount);
        }

        var payment = PaymentEntity.Create(tripId, Code, amount, idempotencyKey, PaymentMethodCodes.SePayV2Provider);
        // Vietcombank and Shinhan accept at most 15 alphanumeric characters.
        payment.ConfigureSePayV2Checkout(bankAccountId, "RID" + Convert.ToHexString(RandomNumberGenerator.GetBytes(6)));
        return payment;
    }
}
