using MatchingPricing.Application.Abstractions.Pricing;
using MatchingPricing.Domain.Pricing;

namespace MatchingPricing.Application.Features.Pricing.Strategies;

public sealed class CalculateRegularPriceStrategy : IPricingStrategy
{
    public string PricingMethod => "Regular";

    public DriverSupplyRule GetSupplyRule(PricingOptions options) => new(0);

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
            discountFactor: 1.0m,
            taxRate: taxRate
        );
    }
}

