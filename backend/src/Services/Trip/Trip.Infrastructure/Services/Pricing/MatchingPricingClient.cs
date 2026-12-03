using BuildingBlocks.SharedKernel.Pricing;
using System.Net.Http.Json;
using System.Text.Json;
using BuildingBlocks.SharedKernel.Exceptions;
using BuildingBlocks.SharedKernel.Retry;
using Trip.Application.Abstractions.Pricing;
using Trip.Domain.Errors;

namespace Trip.Infrastructure.Services.Pricing;

public sealed class MatchingPricingClient(HttpClient client) : IPricingService, ITripMatchingClient
{
    public async Task<TripFare> CalculateFareAsync(
        decimal pickupLatitude,
        decimal pickupLongitude,
        decimal dropoffLatitude,
        decimal dropoffLongitude,
        CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await client.PostAsJsonAsync(
                "price-estimates",
                new { pickupLatitude, pickupLongitude, dropoffLatitude, dropoffLongitude },
                cancellationToken);
            response.EnsureSuccessStatusCode();
            var estimate = await response.Content.ReadFromJsonAsync<PriceEstimate>(cancellationToken);
            if (estimate is not { Fare: > 0, Currency: "VND" })
            {
                throw new AppException(TripErrors.MatchingPricingUnavailable);
            }

            // Older MatchingPricing builds always quoted Regular and omitted the method.
            var pricingMethod = estimate.PricingMethod ?? "Regular";
            if (!PricingMethodCode.IsValid(pricingMethod))
            {
                throw new AppException(TripErrors.MatchingPricingUnavailable);
            }

            return new TripFare(Math.Round(estimate.Fare.Value, 0, MidpointRounding.AwayFromZero), pricingMethod);
        }
        catch (Exception exception) when (IsServiceUnavailable(exception, cancellationToken))
        {
            throw new AppException(TripErrors.MatchingPricingUnavailable);
        }
    }

    public async Task StartMatchingAsync(long tripId, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await client.PostAsync($"internal/dispatch/{tripId}", null, cancellationToken);
            response.EnsureSuccessStatusCode();
        }
        catch (Exception exception) when (IsServiceUnavailable(exception, cancellationToken))
        {
            throw new AppException(TripErrors.MatchingPricingUnavailable);
        }
    }

    public async Task ReleaseDriverAsync(long tripId, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await client.PostAsync($"internal/dispatch/{tripId}/release-driver", null, cancellationToken);
            response.EnsureSuccessStatusCode();
        }
        catch (Exception exception) when (RetryHttp.IsTemporary(exception, cancellationToken))
        {
            throw new AppException(TripErrors.MatchingPricingUnavailable);
        }
        catch (HttpRequestException)
        {
            throw new AppException(TripErrors.DriverReleaseRejected);
        }
    }

    private static bool IsServiceUnavailable(Exception exception, CancellationToken cancellationToken) =>
        exception is HttpRequestException or JsonException
        || exception is OperationCanceledException && !cancellationToken.IsCancellationRequested;

    private sealed record PriceEstimate(decimal? Fare, string? Currency, string? PricingMethod);
}
