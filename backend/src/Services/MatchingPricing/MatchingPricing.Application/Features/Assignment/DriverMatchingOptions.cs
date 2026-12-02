namespace MatchingPricing.Application.Features.Assignment;

public sealed class DriverMatchingOptions
{
    public int MaxRetries { get; init; } = 3;
    public int OfferExpiryPollIntervalSeconds { get; init; } = 2;
}
