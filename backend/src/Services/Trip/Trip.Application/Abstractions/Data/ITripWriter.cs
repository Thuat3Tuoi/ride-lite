using TripEntity = Trip.Domain.Entities.Trip;

namespace Trip.Application.Abstractions.Data;

public interface ITripWriter
{
    Task AddAsync(
        TripEntity trip,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(
        CancellationToken cancellationToken = default);

    Task ReloadAsync(TripEntity trip, CancellationToken cancellationToken);

    Task RequeuePaymentRequestAsync(Guid attemptId, CancellationToken cancellationToken);

    Task<bool> TrySaveRetryAsync(CancellationToken cancellationToken);
}
