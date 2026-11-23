using FluentValidation;

namespace Trip.Application.Features.Trip.Commands.MarkTripPaymentFailed;

public sealed class MarkTripPaymentFailedCommandValidator : AbstractValidator<MarkTripPaymentFailedCommand>
{
    public MarkTripPaymentFailedCommandValidator()
    {
        RuleFor(x => x.TripId).GreaterThan(0);
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
    }
}

