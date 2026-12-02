using BuildingBlocks.SharedKernel.Retry;
using Payment.Application.Abstractions.Data;
using Payment.Application.Features.Checkout;

namespace Payment.Presentation.Workers;

public sealed class TripPaymentSyncWorker(
    IServiceScopeFactory scopes, RetryOptions options, TimeProvider clock, ILogger<TripPaymentSyncWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.PollIntervalSeconds), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var syncs = scope.ServiceProvider.GetRequiredService<ITripPaymentSyncRepository>();
                var ids = await syncs.GetDueIdsAsync(clock.GetUtcNow().UtcDateTime, stoppingToken);
                await Parallel.ForEachAsync(ids, new ParallelOptions
                {
                    CancellationToken = stoppingToken,
                    MaxDegreeOfParallelism = 4
                }, ProcessAsync);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(exception, "Failed to load due Payment-to-Trip synchronizations");
            }
        }
    }

    private async ValueTask ProcessAsync(long paymentId, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var sync = scope.ServiceProvider.GetRequiredService<TripPaymentSynchronization>();
            await sync.ProcessAsync(paymentId, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Failed to synchronize payment {PaymentId} with Trip", paymentId);
        }
    }
}
