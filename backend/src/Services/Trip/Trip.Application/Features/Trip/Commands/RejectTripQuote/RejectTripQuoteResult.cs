namespace Trip.Application.Features.Trip.Commands.RejectTripQuote;

public sealed record RejectTripQuoteResult(
    long Id,
    string Status,
    string? CancelReason,
    DateTimeOffset CancelledAt,
    DateTimeOffset UpdatedAt
);

