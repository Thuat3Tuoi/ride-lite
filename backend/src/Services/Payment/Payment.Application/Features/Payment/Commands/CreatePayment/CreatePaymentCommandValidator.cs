using FluentValidation;
using Payment.Domain.Enumerators;
using Payment.Domain.Errors;

namespace Payment.Application.Features.Payment.Commands.CreatePayment;

public sealed class CreatePaymentCommandValidator : AbstractValidator<CreatePaymentCommand>
{
    public CreatePaymentCommandValidator()
    {
        RuleFor(x => x.TripId)
            .GreaterThan(0)
            .WithState(_ => PaymentErrors.InvalidTripId);

        RuleFor(x => x.PaymentMethod)
            .Must(code => PaymentMethodCodes.IsSupported(code?.Trim().ToUpperInvariant()))
            .WithState(_ => PaymentErrors.PaymentMethodUnsupported);

        RuleFor(x => x.Amount)
            .GreaterThan(0)
            .WithState(_ => PaymentErrors.InvalidAmount);

        RuleFor(x => x.IdempotencyKey)
            .Must(k => k == null || k.Trim().Length <= 128
                && !k.Trim().StartsWith(CreatePaymentHandler.TripCheckoutKeyPrefix, StringComparison.OrdinalIgnoreCase))
            .WithState(_ => PaymentErrors.InvalidParameters);

    }
}

