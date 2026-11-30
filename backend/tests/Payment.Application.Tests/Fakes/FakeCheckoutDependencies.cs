using Payment.Application.Abstractions.Data;
using Payment.Application.Features.Checkout;
using Payment.Application.Features.Payment.Commands.CreatePayment;

namespace Payment.Application.Tests.Fakes;

internal sealed class FakeCheckoutDependencies : IPaymentTripClient
{
    public static CreatePaymentHandler CreateHandler(IPaymentRepository payments) =>
        new(payments, new FakeCheckoutDependencies(), new CheckoutOptions());

    public Task<decimal> GetPayableFareAsync(long tripId, CancellationToken cancellationToken) =>
        Task.FromResult(50000m);

    public Task MarkPaidAsync(long tripId, long paymentId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}
