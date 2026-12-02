using MatchingPricing.Application.Abstractions.Data;
using MatchingPricing.Application.Abstractions.Messaging;

namespace MatchingPricing.Application.Features.Assignment.Queries.GetActiveDriverOffers;

public sealed class GetActiveDriverOffersHandler(IDriverAssignmentRepository assignmentRepository)
    : IQueryHandler<GetActiveDriverOffersQuery, IReadOnlyList<AssignmentDto>>
{
    public async Task<IReadOnlyList<AssignmentDto>> HandleAsync(
        GetActiveDriverOffersQuery query,
        CancellationToken cancellationToken = default)
    {
        var offers = await assignmentRepository.GetActiveOffersByDriverIdAsync(
            query.DriverId, DateTimeOffset.UtcNow, cancellationToken);

        return offers.Select(AssignmentDto.From).ToList();
    }
}
