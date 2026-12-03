namespace MatchingPricing.Presentation.Contracts.Responses;

public sealed record CalculatePriceResponse(
    decimal Price,
    string PricingMethod
);
