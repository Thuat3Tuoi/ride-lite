using FluentValidation;

namespace Trip.Application.Features.Trip.Commands.RetryTripPayment;

public sealed class RetryTripPaymentCommandValidator : AbstractValidator<RetryTripPaymentCommand>
{
    public RetryTripPaymentCommandValidator()
    {
        RuleFor(x => x.TripId).GreaterThan(0);
    }
}

