using Trip.Application.Abstractions.Messaging;
using Trip.Application.Abstractions.Pricing;

namespace Trip.Application.Features.Trip.Queries.GetTripQuote;

public sealed class GetTripQuoteHandler : IQueryHandler<GetTripQuoteQuery, GetTripQuoteResult>
{
    private readonly IPricingService _pricingService;

    public GetTripQuoteHandler(IPricingService pricingService)
    {
        _pricingService = pricingService;
    }

    public async Task<GetTripQuoteResult> HandleAsync(
        GetTripQuoteQuery query,
        CancellationToken cancellationToken = default)
    {
        var fare = await _pricingService.CalculateFareAsync(
            query.PickupLatitude,
            query.PickupLongitude,
            query.DropoffLatitude,
            query.DropoffLongitude,
            cancellationToken
        );

        return new GetTripQuoteResult(
            fare.Amount,
            query.PickupLatitude,
            query.PickupLongitude,
            query.DropoffLatitude,
            query.DropoffLongitude,
            fare.PricingMethod
        );
    }
}

