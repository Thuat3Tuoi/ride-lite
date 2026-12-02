using Payment.Domain.Entities;

namespace Payment.Application.Abstractions.Data;

public interface ITripPaymentSyncRepository
{
    Task<TripPaymentSync?> GetAsync(long paymentId, CancellationToken cancellationToken);
    Task<long[]> GetDueIdsAsync(DateTime now, CancellationToken cancellationToken);
    Task<bool> SaveAsync(CancellationToken cancellationToken);
}
