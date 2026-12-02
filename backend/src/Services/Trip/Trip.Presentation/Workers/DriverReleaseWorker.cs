using BuildingBlocks.SharedKernel.Retry;
using Trip.Application.Abstractions.Data;
using Trip.Application.Features.DriverRelease;

namespace Trip.Presentation.Workers;

public sealed class DriverReleaseWorker(
    IServiceScopeFactory scopes, RetryOptions options, TimeProvider clock, ILogger<DriverReleaseWorker> logger)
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
                var tripReader = scope.ServiceProvider.GetRequiredService<ITripReader>();
                var ids = await tripReader.GetDueDriverReleaseIdsAsync(clock.GetUtcNow().UtcDateTime, stoppingToken);

                await Parallel.ForEachAsync(ids, new ParallelOptions
                {
                    CancellationToken = stoppingToken,
                    MaxDegreeOfParallelism = 4
                }, ReleaseAsync);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(exception, "Failed to load due driver releases");
            }
        }
    }

    private async ValueTask ReleaseAsync(long tripId, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var tripReader = scope.ServiceProvider.GetRequiredService<ITripReader>();
            if (await tripReader.GetByIdAsync(tripId, cancellationToken) is { } trip)
            {
                var delivery = scope.ServiceProvider.GetRequiredService<DriverReleaseDelivery>();
                await delivery.ProcessAsync(trip, restartExhausted: false, cancellationToken);
            }
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Failed to release driver after trip {TripId}", tripId);
        }
    }
}
