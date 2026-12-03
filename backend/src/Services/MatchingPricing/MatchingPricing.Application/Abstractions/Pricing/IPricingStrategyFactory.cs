namespace MatchingPricing.Application.Abstractions.Pricing;

/// <summary>
/// Factory interface for retrieving the appropriate pricing strategy based on the pricing method.
/// </summary>
public interface IPricingStrategyFactory
{
    int NearbyDriverLimit { get; }
    string SelectMethod(int nearbyDrivers);
    bool Supports(string? pricingMethod);
    IPricingStrategy GetPricingStrategy(string pricingMethod);
}

