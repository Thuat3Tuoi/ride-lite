using MatchingPricing.Application.Abstractions.Pricing;
using MatchingPricing.Domain.Enumerators;

namespace MatchingPricing.Application.Tests.Fakes;

public sealed class FakePricingCalculator : IPricingCalculator
{
    public decimal FixedFare { get; set; } = 45000m;

    public (decimal Fare, double DistanceKm) CalculateFare(
        decimal pickupLatitude, decimal pickupLongitude, decimal dropoffLatitude, decimal dropoffLongitude,
        PricingMethod pricingMethod)
    {
        return (FixedFare, 4.25);
    }
}

