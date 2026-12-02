using BuildingBlocks.SharedKernel.Retry;
using Payment.Application.Abstractions.Data;
using Payment.Domain.Errors;

namespace Payment.Application.Features.Checkout;

public sealed class TripPaymentSynchronization(
    ITripPaymentSyncRepository repository, IPaymentTripClient trips, RetryExecutor executor)
{
    public async Task ProcessAsync(long paymentId, CancellationToken cancellationToken)
    {
        if (await repository.GetAsync(paymentId, cancellationToken) is { } job)
        {
            await executor.TryRunAsync(job, repository.SaveAsync,
                token => trips.MarkPaidAsync(job.TripId, job.PaymentId, token),
                PaymentErrors.CheckoutUnavailable, cancellationToken);
        }
    }

    public async Task<RetrySnapshot?> GetStatusAsync(long paymentId, CancellationToken cancellationToken) =>
        (await repository.GetAsync(paymentId, cancellationToken))?.Snapshot();

    public async Task<bool> RequeueAsync(long paymentId, CancellationToken cancellationToken)
    {
        if (await repository.GetAsync(paymentId, cancellationToken) is not { Status: RetryStatus.Exhausted } job)
        {
            return false;
        }

        job.Restart();
        return await repository.SaveAsync(cancellationToken);
    }
}
