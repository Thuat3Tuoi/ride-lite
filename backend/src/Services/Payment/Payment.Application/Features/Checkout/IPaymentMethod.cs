using PaymentEntity = Payment.Domain.Entities.Payment;

namespace Payment.Application.Features.Checkout;

public interface IPaymentMethod
{
    string Code { get; }
    string Name { get; }

    bool IsAvailable(CheckoutOptions options);
    PaymentEntity CreateCheckout(long tripId, decimal amount, string? idempotencyKey);
}
