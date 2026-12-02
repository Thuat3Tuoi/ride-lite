using MatchingPricing.Application.Abstractions.Data;
using MatchingPricing.Application.Abstractions.Messaging;

namespace MatchingPricing.Application.Features.Assignment.Queries.GetAssignmentsByTripId;

public sealed class GetAssignmentsByTripIdHandler : IQueryHandler<GetAssignmentsByTripIdQuery, GetAssignmentsByTripIdResult>
{
    private readonly IDriverAssignmentRepository _assignmentRepository;

    public GetAssignmentsByTripIdHandler(IDriverAssignmentRepository assignmentRepository)
    {
        _assignmentRepository = assignmentRepository;
    }

    public async Task<GetAssignmentsByTripIdResult> HandleAsync(
        GetAssignmentsByTripIdQuery query,
        CancellationToken cancellationToken = default)
    {
        var assignments = await _assignmentRepository.GetByTripIdAsync(query.TripId, cancellationToken);

        return new GetAssignmentsByTripIdResult(assignments.Select(AssignmentDto.From).ToList());
    }
}

