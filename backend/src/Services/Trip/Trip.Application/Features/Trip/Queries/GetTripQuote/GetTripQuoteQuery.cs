namespace Trip.Application.Features.Trip.Queries.GetTripQuote;

public sealed record GetTripQuoteQuery(
    decimal PickupLatitude,
    decimal PickupLongitude,
    decimal DropoffLatitude,
    decimal DropoffLongitude
);

