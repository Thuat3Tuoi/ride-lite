using Trip.Domain.Enumerators;
using TripEntity = Trip.Domain.Entities.Trip;

namespace Trip.Application.Abstractions.Data;

public interface ITripReader
{
    Task<TripEntity?> GetByIdAsync(
        long id,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TripEntity>> GetByRiderIdAsync(
        long riderId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TripEntity>> GetByDriverIdAsync(
        long driverId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TripEntity>> GetByStatusAsync(
        TripStatus status,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TripEntity>> GetAllAsync(
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default);

    Task<long[]> GetDueDriverReleaseIdsAsync(DateTime now, CancellationToken cancellationToken);
}

