using MatchingPricing.Application.Abstractions.Data;
using MatchingPricing.Application.Abstractions.Messaging;
using MatchingPricing.Application.Abstractions.Pricing;
using MatchingPricing.Domain.Enumerators;

namespace MatchingPricing.Application.Features.Pricing.Queries.EstimatePrice;

public sealed class EstimatePriceHandler(
    IDriverRepository drivers,
    IPricingCalculator calculator,
    PricingOptions options) : IQueryHandler<EstimatePriceQuery, EstimatePriceResult>
{
    public async Task<EstimatePriceResult> HandleAsync(
        EstimatePriceQuery query,
        CancellationToken cancellationToken = default)
    {
        var nearby = await drivers.GetAvailableNearbyDriversAsync(
            query.PickupLatitude,
            query.PickupLongitude,
            limit: options.DiscountMinNearbyDrivers,
            cancellationToken: cancellationToken);
        var method = nearby.Count switch
        {
            var count when count >= options.DiscountMinNearbyDrivers => PricingMethod.Discounted,
            var count when count > 0 && count <= options.SurgeMaxNearbyDrivers => PricingMethod.Surge,
            _ => PricingMethod.Regular
        };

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

