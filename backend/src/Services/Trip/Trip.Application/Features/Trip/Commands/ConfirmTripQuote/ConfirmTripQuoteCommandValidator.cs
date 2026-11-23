using FluentValidation;

namespace Trip.Application.Features.Trip.Commands.ConfirmTripQuote;

public sealed class ConfirmTripQuoteCommandValidator : AbstractValidator<ConfirmTripQuoteCommand>
{
    public ConfirmTripQuoteCommandValidator()
    {
        RuleFor(x => x.TripId).GreaterThan(0);
    }
}

