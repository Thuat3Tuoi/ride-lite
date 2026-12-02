using MatchingPricing.Domain.Enumerators;

namespace MatchingPricing.Application.Abstractions.Pricing;

public interface IPricingCalculator
{
    (decimal Fare, double DistanceKm) CalculateFare(
        decimal pickupLatitude,
        decimal pickupLongitude,
        decimal dropoffLatitude,
        decimal dropoffLongitude,
        PricingMethod pricingMethod);
}

