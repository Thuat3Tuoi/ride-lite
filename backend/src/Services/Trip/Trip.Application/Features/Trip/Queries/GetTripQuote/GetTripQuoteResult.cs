namespace Trip.Application.Features.Trip.Queries.GetTripQuote;

public sealed record GetTripQuoteResult(
    decimal EstimatedFare,
    decimal PickupLatitude,
    decimal PickupLongitude,
    decimal DropoffLatitude,
    decimal DropoffLongitude,
    string PricingMethod
);

