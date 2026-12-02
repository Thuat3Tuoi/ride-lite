namespace Trip.Application.Features.Trip.Commands.ConfirmTripQuote;

public sealed record ConfirmTripQuoteResult(
    long Id,
    string Status,
    DateTimeOffset QuoteConfirmedAt,
    DateTimeOffset UpdatedAt,
    decimal Cost,
    string? PricingMethod
);

