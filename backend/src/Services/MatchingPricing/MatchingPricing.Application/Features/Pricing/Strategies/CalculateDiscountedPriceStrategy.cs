using MatchingPricing.Application.Abstractions.Pricing;
using MatchingPricing.Domain.Pricing;

namespace MatchingPricing.Application.Features.Pricing.Strategies;

public sealed class CalculateDiscountedPriceStrategy : IPricingStrategy
{
    public string PricingMethod => "Discounted";

    public DriverSupplyRule GetSupplyRule(PricingOptions options) => new(options.DiscountMinNearbyDrivers, Priority: 1);

    public decimal CalculateTripFare(
        decimal costPerDistance,
        decimal distance,
        decimal costPerTime,
        decimal estimatedTime,
        decimal additionalFee,
        decimal taxRate)
    {
        return PriceFormula.CalculateTripPrice(
            costPerDistance,
            distance,
            costPerTime,
            estimatedTime,
            surgeMultiplier: 1.0m,
            additionalFee: additionalFee,
            discountFactor: 0.8m,
            taxRate: taxRate
        );
    }
}

