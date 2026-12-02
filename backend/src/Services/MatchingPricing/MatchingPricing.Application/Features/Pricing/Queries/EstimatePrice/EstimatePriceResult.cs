using MatchingPricing.Domain.Enumerators;

namespace MatchingPricing.Application.Features.Pricing.Queries.EstimatePrice;

public sealed record EstimatePriceResult(
    decimal Fare,
    double DistanceKm,
    PricingMethod PricingMethod,
    string Currency = "VND"
);

