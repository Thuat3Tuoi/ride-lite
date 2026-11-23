using FluentValidation;

namespace Trip.Application.Features.Trip.Commands.DropOffTrip;

public sealed class DropOffTripCommandValidator : AbstractValidator<DropOffTripCommand>
{
    public DropOffTripCommandValidator()
    {
        RuleFor(x => x.TripId).GreaterThan(0);
    }
}

