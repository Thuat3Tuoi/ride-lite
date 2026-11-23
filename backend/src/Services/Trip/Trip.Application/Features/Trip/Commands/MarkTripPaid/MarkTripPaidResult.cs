namespace Trip.Application.Features.Trip.Commands.MarkTripPaid;

public sealed record MarkTripPaidResult(
    long Id,
    string Status,
    long PaymentId,
    DateTimeOffset PaidAt,
    DateTimeOffset UpdatedAt
);

