using BuildingBlocks.SharedKernel.Exceptions;
using Trip.Domain.Errors;

namespace Trip.Application.Abstractions.Pricing;

public sealed class RejectedTripMatchingException(long tripId) : AppException(TripErrors.MatchingRequestRejected)
{
    public long TripId { get; } = tripId;
}
