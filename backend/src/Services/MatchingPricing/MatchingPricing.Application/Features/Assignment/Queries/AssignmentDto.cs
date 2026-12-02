using MatchingPricing.Domain.Entities;

namespace MatchingPricing.Application.Features.Assignment.Queries;

public sealed record AssignmentDto(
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
    internal static AssignmentDto From(DriverAssignment assignment) => new(
        assignment.Id,
        assignment.TripId,
        assignment.DriverId,
        assignment.Status.ToString(),
        assignment.OfferedAt,
        assignment.ExpiresAt,
        assignment.RespondedAt,
        assignment.CreatedAt,
        assignment.UpdatedAt
    );
}
