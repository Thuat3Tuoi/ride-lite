namespace Trip.Application.Features.Trip.Commands.MarkTripPaymentFailed;

public sealed record MarkTripPaymentFailedCommand(long TripId, string Reason);

