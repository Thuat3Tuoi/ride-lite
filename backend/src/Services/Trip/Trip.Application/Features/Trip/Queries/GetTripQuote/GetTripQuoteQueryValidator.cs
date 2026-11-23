using FluentValidation;

namespace Trip.Application.Features.Trip.Queries.GetTripQuote;

public sealed class GetTripQuoteQueryValidator : AbstractValidator<GetTripQuoteQuery>
{
    public GetTripQuoteQueryValidator()
    {
        RuleFor(x => x.PickupLatitude).InclusiveBetween(-90, 90);
        RuleFor(x => x.PickupLongitude).InclusiveBetween(-180, 180);
        RuleFor(x => x.DropoffLatitude).InclusiveBetween(-90, 90);
        RuleFor(x => x.DropoffLongitude).InclusiveBetween(-180, 180);
    }
}

