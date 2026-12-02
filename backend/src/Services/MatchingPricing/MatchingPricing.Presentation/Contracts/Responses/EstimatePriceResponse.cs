using MatchingPricing.Domain.Enumerators;

namespace MatchingPricing.Presentation.Contracts.Responses;

public sealed record EstimatePriceResponse(
    decimal Fare,
    double DistanceKm,
    string Currency,
    PricingMethod PricingMethod
);

