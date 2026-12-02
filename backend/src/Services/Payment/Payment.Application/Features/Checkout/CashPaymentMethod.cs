using Payment.Domain.Enumerators;
using PaymentEntity = Payment.Domain.Entities.Payment;

namespace Payment.Application.Features.Checkout;

internal sealed class CashPaymentMethod : IPaymentMethod
{
    public string Code => PaymentMethodCodes.Cash;
    public string Name => "Tiền mặt";

    public bool IsAvailable(CheckoutOptions options) => true;

    public PaymentEntity CreateCheckout(long tripId, decimal amount, string? idempotencyKey)
    {
        var payment = PaymentEntity.Create(tripId, Code, amount, idempotencyKey, PaymentMethodCodes.Cash);
        payment.ConfigureTripCheckout();
        return payment;
    }
}
