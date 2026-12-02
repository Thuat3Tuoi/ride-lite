namespace MatchingPricing.Application.Features.Pricing;

public sealed class PricingOptions
{
    public int SurgeMaxNearbyDrivers { get; init; } = 1;
    public int DiscountMinNearbyDrivers { get; init; } = 5;
}
