namespace Trip.Application.Features.Trip.Commands.MarkTripPaid;

public sealed record MarkTripPaidCommand(long TripId, long PaymentId);

