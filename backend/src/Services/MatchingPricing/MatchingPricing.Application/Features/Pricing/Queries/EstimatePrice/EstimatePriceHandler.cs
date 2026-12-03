using MatchingPricing.Application.Abstractions.Data;
using MatchingPricing.Application.Abstractions.Messaging;
using MatchingPricing.Application.Abstractions.Pricing;

namespace MatchingPricing.Application.Features.Pricing.Queries.EstimatePrice;

public sealed class EstimatePriceHandler(
    IDriverRepository drivers,
    IPricingCalculator calculator,
    IPricingStrategyFactory strategies) : IQueryHandler<EstimatePriceQuery, EstimatePriceResult>
{
    public async Task<EstimatePriceResult> HandleAsync(
        EstimatePriceQuery query,
        CancellationToken cancellationToken = default)
    {
        var nearby = await drivers.GetAvailableNearbyDriversAsync(
            query.PickupLatitude,
            query.PickupLongitude,
            limit: strategies.NearbyDriverLimit,
            cancellationToken: cancellationToken);
        var method = strategies.SelectMethod(nearby.Count);

        var (fare, distanceKm) = calculator.CalculateFare(
            query.PickupLatitude,
            query.PickupLongitude,
            query.DropoffLatitude,
            query.DropoffLongitude,
            method
        );

        return new EstimatePriceResult(fare, distanceKm, method);
    }
}

