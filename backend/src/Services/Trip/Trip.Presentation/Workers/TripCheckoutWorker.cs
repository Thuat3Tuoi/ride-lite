using BuildingBlocks.SharedKernel.Retry;
using Trip.Application.Abstractions.Data;
using Trip.Application.Features.Checkout;
using Trip.Domain.Enumerators;

namespace Trip.Presentation.Workers;

public sealed class TripCheckoutWorker(
    IServiceScopeFactory scopes, RetryOptions options, TimeProvider clock, ILogger<TripCheckoutWorker> logger)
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
                var trips = scope.ServiceProvider.GetRequiredService<ITripRepository>();
                var ids = await trips.GetDueCheckoutIdsAsync(clock.GetUtcNow().UtcDateTime, stoppingToken);
                await Parallel.ForEachAsync(ids, new ParallelOptions
                {
                    CancellationToken = stoppingToken,
                    MaxDegreeOfParallelism = 4
                }, ProcessAsync);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(exception, "Failed to load due Trip checkout retries");
            }
        }
    }

    private async ValueTask ProcessAsync(long tripId, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var trips = scope.ServiceProvider.GetRequiredService<ITripRepository>();
            if (await trips.GetByIdAsync(tripId, cancellationToken) is
                { Status: TripStatus.PAYMENT_PENDING or TripStatus.PAID or TripStatus.COMPLETED } trip)
            {
                await scope.ServiceProvider.GetRequiredService<TripCheckoutCoordinator>().ProcessAsync(trip, cancellationToken);
            }
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Failed to process checkout retry for trip {TripId}", tripId);
        }
    }
}
