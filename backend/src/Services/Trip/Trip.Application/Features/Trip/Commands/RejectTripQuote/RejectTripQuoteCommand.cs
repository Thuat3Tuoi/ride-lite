namespace Trip.Application.Features.Trip.Commands.RejectTripQuote;

public sealed record RejectTripQuoteCommand(long TripId, string? Reason = null);

