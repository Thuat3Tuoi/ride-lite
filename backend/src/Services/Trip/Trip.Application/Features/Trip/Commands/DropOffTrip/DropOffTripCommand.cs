namespace Trip.Application.Features.Trip.Commands.DropOffTrip;

public sealed record DropOffTripCommand(long TripId, string? PaymentMethod = null);

