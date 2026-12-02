using MatchingPricing.Application.Features.Assignment.Queries;

namespace MatchingPricing.Presentation.Contracts.Responses;

public sealed record DriverAssignmentResponse(
    long Id,
    long TripId,
    long DriverId,
    string Status,
    DateTimeOffset OfferedAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? RespondedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt
)
{
    internal static DriverAssignmentResponse From(AssignmentDto assignment) => new(
        assignment.Id,
        assignment.TripId,
        assignment.DriverId,
        assignment.Status,
        assignment.OfferedAt,
        assignment.ExpiresAt,
        assignment.RespondedAt,
        assignment.CreatedAt,
        assignment.UpdatedAt
    );
}

