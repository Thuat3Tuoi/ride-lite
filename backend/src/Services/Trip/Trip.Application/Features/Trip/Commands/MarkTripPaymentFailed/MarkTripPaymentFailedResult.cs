namespace Trip.Application.Features.Trip.Commands.MarkTripPaymentFailed;

public sealed record MarkTripPaymentFailedResult(
    long Id,
    string Status,
    string? FailureReason,
    DateTimeOffset UpdatedAt
);

