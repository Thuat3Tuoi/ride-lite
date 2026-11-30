using BuildingBlocks.SharedKernel.Exceptions;
using Payment.Application.Abstractions.Data;
using Payment.Application.Abstractions.Messaging;
using Payment.Application.Features.Checkout;
using Payment.Domain.Enumerators;
using Payment.Domain.Errors;
using PaymentEntity = Payment.Domain.Entities.Payment;

namespace Payment.Application.Features.Payment.Commands.CreatePayment;

public sealed class CreatePaymentHandler(
    IPaymentRepository paymentRepository,
    IPaymentTripClient tripClient,
    CheckoutOptions checkoutOptions
) : ICommandHandler<CreatePaymentCommand, CreatePaymentResult>
{
    public async Task<CreatePaymentResult> HandleAsync(
        CreatePaymentCommand command,
        CancellationToken cancellationToken = default)
    {
        var paymentMethod = command.PaymentMethod?.Trim().ToUpperInvariant();
        if (!PaymentMethodCodes.IsSupported(paymentMethod))
        {
            throw new AppException(PaymentErrors.PaymentMethodUnsupported);
        }

        var usesSePay = PaymentMethodCodes.IsOnline(paymentMethod);
        if (usesSePay && !checkoutOptions.SePayEnabled)
        {
            throw new AppException(PaymentErrors.CheckoutUnavailable);
        }

        var payment = PaymentEntity.Create(
            command.TripId,
            paymentMethod!,
            command.Amount,
            command.IdempotencyKey,
            usesSePay ? PaymentMethodCodes.SePayProvider : PaymentMethodCodes.Cash
        );

        // 2. Kiểm tra trùng idempotency key (nếu có)
        if (!string.IsNullOrWhiteSpace(payment.IdempotencyKey))
        {
            var exists = await paymentRepository.ExistsByIdempotencyKeyAsync(
                payment.IdempotencyKey,
                cancellationToken
            );

            if (exists)
            {
                throw new AppException(PaymentErrors.DuplicateIdempotencyKey);
            }
        }

        var fare = await tripClient.GetPayableFareAsync(command.TripId, cancellationToken);
        var cannotEncodeVnd = usesSePay && fare != decimal.Truncate(fare);
        if (fare != command.Amount || cannotEncodeVnd)
        {
            throw new AppException(PaymentErrors.InvalidAmount);
        }

        payment.ConfigureTripCheckout(usesSePay ? $"RID-{Guid.NewGuid():N}" : null);

        await paymentRepository.AddAsync(payment, cancellationToken);
        await paymentRepository.SaveChangesAsync(cancellationToken);

        return new CreatePaymentResult(
            payment.Id,
            payment.TripId,
            payment.PaymentMethod,
            payment.Amount,
            payment.Status.ToString(),
            payment.IdempotencyKey,
            payment.CreatedAt,
            payment.InvoiceNumber is not null
        );
    }
}
