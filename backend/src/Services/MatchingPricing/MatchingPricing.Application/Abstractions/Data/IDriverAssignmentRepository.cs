using MatchingPricing.Domain.Entities;

namespace MatchingPricing.Application.Abstractions.Data;

public interface IDriverAssignmentRepository
{
    Task<long?> GetTripIdAsync(long assignmentId, CancellationToken cancellationToken);

    Task<TResult> InTripTransactionAsync<TResult>(
        long tripId,
        Func<Task<TResult>> action,
        CancellationToken cancellationToken);

    Task<long[]> GetTripIdsWithDueOffersAsync(DateTimeOffset now, long afterTripId, CancellationToken cancellationToken);

    Task<DriverAssignment?> GetByIdAsync(
        long id,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DriverAssignment>> GetByTripIdAsync(
        long tripId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DriverAssignment>> GetActiveOffersByDriverIdAsync(
        long driverId,
        DateTimeOffset now,
        CancellationToken cancellationToken = default);

    Task<DriverAssignment?> GetAcceptedAssignmentForTripAsync(
        long tripId,
        CancellationToken cancellationToken = default);

    Task AddAsync(
        DriverAssignment assignment,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(
        CancellationToken cancellationToken = default);
}

