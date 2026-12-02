using BuildingBlocks.SharedKernel.Retry;
using Microsoft.EntityFrameworkCore;
using Payment.Application.Abstractions.Data;
using Payment.Domain.Entities;
using Payment.Infrastructure.Data.DataContext;

namespace Payment.Infrastructure.Data.Repositories;

public sealed class TripPaymentSyncRepository(ApplicationDbContext context) : ITripPaymentSyncRepository
{
    public Task<TripPaymentSync?> GetAsync(long paymentId, CancellationToken cancellationToken) =>
        context.TripPaymentSyncs.SingleOrDefaultAsync(sync => sync.PaymentId == paymentId, cancellationToken);

    public Task<long[]> GetDueIdsAsync(DateTime now, CancellationToken cancellationToken) =>
        context.TripPaymentSyncs.Where(sync => sync.NextAttemptAt <= now
                && (sync.Status == RetryStatus.Pending || sync.Status == RetryStatus.Running))
            .OrderBy(sync => sync.NextAttemptAt)
            .ThenBy(sync => sync.PaymentId)
            .Select(sync => sync.PaymentId)
            .Take(32)
            .ToArrayAsync(cancellationToken);

    public async Task<bool> SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }
}
