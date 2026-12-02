using MatchingPricing.Application.Abstractions.Data;
using MatchingPricing.Application.Features.Assignment;

namespace MatchingPricing.Presentation.Workers;

public sealed class OfferExpiryWorker(
    IServiceScopeFactory scopes, DriverMatchingOptions options, ILogger<OfferExpiryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.OfferExpiryPollIntervalSeconds));
        var afterTripId = 0L;

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var assignments = scope.ServiceProvider.GetRequiredService<IDriverAssignmentRepository>();
                var tripIds = await assignments.GetTripIdsWithDueOffersAsync(DateTimeOffset.UtcNow, afterTripId, stoppingToken);
                afterTripId = tripIds.LastOrDefault();

                await Parallel.ForEachAsync(tripIds, new ParallelOptions
                {
                    CancellationToken = stoppingToken,
                    MaxDegreeOfParallelism = 4
                }, ProcessTripAsync);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(exception, "Failed to load expired driver offers");
            }
        }
    }

    private async ValueTask ProcessTripAsync(long tripId, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var dispatch = scope.ServiceProvider.GetRequiredService<AssignmentDispatch>();
            await dispatch.ProcessExpiredAsync(tripId, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(exception, "Failed to process expired driver offers for trip {TripId}", tripId);
        }
    }
}
