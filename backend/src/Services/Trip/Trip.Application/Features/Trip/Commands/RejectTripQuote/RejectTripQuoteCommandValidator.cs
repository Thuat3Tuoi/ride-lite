using FluentValidation;

namespace Trip.Application.Features.Trip.Commands.RejectTripQuote;

public sealed class RejectTripQuoteCommandValidator : AbstractValidator<RejectTripQuoteCommand>
{
    public RejectTripQuoteCommandValidator()
    {
        RuleFor(x => x.TripId).GreaterThan(0);
        RuleFor(x => x.Reason).MaximumLength(500);
    }
}

