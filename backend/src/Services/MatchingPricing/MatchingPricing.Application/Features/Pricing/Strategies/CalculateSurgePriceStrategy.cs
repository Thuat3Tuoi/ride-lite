using MatchingPricing.Application.Abstractions.Pricing;
using MatchingPricing.Domain.Pricing;

namespace MatchingPricing.Application.Features.Pricing.Strategies;

public sealed class CalculateSurgePriceStrategy : IPricingStrategy
{
    public string PricingMethod => "Surge";

    public DriverSupplyRule GetSupplyRule(PricingOptions options) => new(1, options.SurgeMaxNearbyDrivers, Priority: 1);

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
            surgeMultiplier: 1.5m,
            additionalFee: additionalFee,
            discountFactor: 1.0m,
            taxRate: taxRate
        );
    }
}

