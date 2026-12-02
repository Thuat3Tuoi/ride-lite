using MatchingPricing.Application.Abstractions.Pricing;
using MatchingPricing.Domain.Enumerators;
using MatchingPricing.Domain.Geography;

namespace MatchingPricing.Infrastructure.Services.Pricing;

public sealed class PricingCalculator : IPricingCalculator
{
    private readonly IPricingService _pricingService;

    public PricingCalculator(IPricingService pricingService)
    {
        _pricingService = pricingService;
    }

    public (decimal Fare, double DistanceKm) CalculateFare(
        decimal pickupLatitude,
        decimal pickupLongitude,
        decimal dropoffLatitude,
        decimal dropoffLongitude,
        PricingMethod pricingMethod)
    {
        var distanceKm = GeoDistance.KilometersBetween(pickupLatitude, pickupLongitude, dropoffLatitude, dropoffLongitude);
        var distance = (decimal)distanceKm;
        var estimatedTimeMinutes = Math.Max(5m, Math.Round(distance * 2.5m, 1));

        var fare = _pricingService.CalculateTripPrice(
            costPerDistance: 10000m,
            distance: distance,
            costPerTime: 500m,
            estimatedTime: estimatedTimeMinutes,
            additionalFee: 0m,
            taxRate: 0.08m,
            pricingMethod: pricingMethod
        );

        return (fare, Math.Round(distanceKm, 2));
    }
}

