namespace MatchingPricing.Application.Features.Pricing.Queries.CalculatePrice;

public sealed record CalculatePriceResult(
    decimal Price,
    string PricingMethod
);

