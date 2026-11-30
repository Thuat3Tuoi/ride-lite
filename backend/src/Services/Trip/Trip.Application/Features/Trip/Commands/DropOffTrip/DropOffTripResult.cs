namespace Trip.Application.Features.Trip.Commands.DropOffTrip;

public sealed record DropOffTripResult(
    long Id,
    string Status,
    DateTimeOffset DroppedOffAt,
    DateTimeOffset UpdatedAt,
    long? PaymentId = null,
    string? CheckoutUrl = null
);

