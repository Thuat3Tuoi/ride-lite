namespace Trip.Application.Features.Trip.Commands.DropOffTrip;

public sealed record DropOffTripResult(
    long Id,
    string Status,
    DateTimeOffset DroppedOffAt,
    DateTimeOffset UpdatedAt
);

