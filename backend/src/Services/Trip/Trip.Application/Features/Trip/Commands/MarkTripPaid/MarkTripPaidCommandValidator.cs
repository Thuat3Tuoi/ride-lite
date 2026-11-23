using FluentValidation;

namespace Trip.Application.Features.Trip.Commands.MarkTripPaid;

public sealed class MarkTripPaidCommandValidator : AbstractValidator<MarkTripPaidCommand>
{
    public MarkTripPaidCommandValidator()
    {
        RuleFor(x => x.TripId).GreaterThan(0);
        RuleFor(x => x.PaymentId).GreaterThan(0);
    }
}

