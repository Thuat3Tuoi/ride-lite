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
    internal const string TripCheckoutKeyPrefix = "trip-checkout-";

    public async Task<CreatePaymentResult> HandleAsync(
        CreatePaymentCommand command,
        CancellationToken cancellationToken = default)
    {
        var payment = CreateCheckout(command);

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
        if (fare != command.Amount || payment.InvoiceNumber is not null && fare != decimal.Truncate(fare))
        {
            throw new AppException(PaymentErrors.InvalidAmount);
        }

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

    public async Task<PaymentEntity> OpenTripCheckoutAsync(
        long tripId, Guid attemptId, string method, decimal amount, CancellationToken cancellationToken)
    {
        if (amount <= 0)
        {
            throw new AppException(PaymentErrors.InvalidAmount);
        }

        var key = TripCheckoutKeyPrefix + attemptId.ToString("N");
        var existing = await paymentRepository.FindTripCheckoutAsync(tripId, key, cancellationToken);
        if (existing is not null)
        {
            if (existing.PaymentMethod != method || existing.Amount != amount
                || existing.Status is not (PaymentStatus.Pending or PaymentStatus.Processing or PaymentStatus.Succeeded))
            {
                throw new AppException(PaymentErrors.InvalidCheckoutState);
            }

            return existing;
        }

        var payment = CreateCheckout(new CreatePaymentCommand(tripId, method, amount, key));
        if (payment.InvoiceNumber is not null && amount != decimal.Truncate(amount))
        {
            throw new AppException(PaymentErrors.InvalidAmount);
        }

        await paymentRepository.AddAsync(payment, cancellationToken);
        await paymentRepository.SaveChangesAsync(cancellationToken);
        return payment;
    }

    private PaymentEntity CreateCheckout(CreatePaymentCommand command)
    {
        var method = command.PaymentMethod?.Trim().ToUpperInvariant();
        if (!PaymentMethodCodes.IsSupported(method))
        {
            throw new AppException(PaymentErrors.PaymentMethodUnsupported);
        }

        var usesSePay = PaymentMethodCodes.IsOnline(method);
        if (usesSePay && !checkoutOptions.SePayEnabled)
        {
            throw new AppException(PaymentErrors.CheckoutUnavailable);
        }

        var payment = PaymentEntity.Create(command.TripId, method!, command.Amount, command.IdempotencyKey,
            usesSePay ? PaymentMethodCodes.SePayProvider : PaymentMethodCodes.Cash);
        payment.ConfigureTripCheckout(usesSePay ? $"RID-{Guid.NewGuid():N}" : null);
        return payment;
    }
}
