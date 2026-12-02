using Payment.Domain.Enumerators;
using PaymentEntity = Payment.Domain.Entities.Payment;

namespace Payment.Application.Features.Checkout;

internal sealed class SePayPaymentMethod(string code, string name) : IPaymentMethod
{
    public string Code { get; } = code;
    public string Name { get; } = name;

    public bool IsAvailable(CheckoutOptions options) => options.SePayEnabled;

    public PaymentEntity CreateCheckout(long tripId, decimal amount, string? idempotencyKey)
    {
        var payment = PaymentEntity.Create(tripId, Code, amount, idempotencyKey, PaymentMethodCodes.SePayProvider);
        payment.ConfigureTripCheckout($"RID-{Guid.NewGuid():N}");
        return payment;
    }
}
