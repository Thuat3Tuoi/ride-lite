namespace Trip.Application.Features.Trip.Commands.RetryTripQuote;

public sealed record RetryTripQuoteResult(long Id, decimal Cost, string? PricingMethod, string Status);
