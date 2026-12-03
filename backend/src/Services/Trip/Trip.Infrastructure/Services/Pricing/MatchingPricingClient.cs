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
        using var response = await SendMatchingRequestAsync(() => client.PostAsJsonAsync(
            "price-estimates", new { pickupLatitude, pickupLongitude, dropoffLatitude, dropoffLongitude },
            cancellationToken), cancellationToken);
        PriceEstimate? estimate;
        try
        {
            estimate = await response.Content.ReadFromJsonAsync<PriceEstimate>(cancellationToken);
        }
        catch (JsonException)
        {
            throw new AppException(TripErrors.MatchingRequestRejected);
        }

        // Older MatchingPricing builds always quoted Regular and omitted the method.
        var method = estimate?.PricingMethod ?? "Regular";
        if (estimate is not { Fare: > 0, Currency: "VND" } || !PricingMethodCode.IsValid(method))
        {
            throw new AppException(TripErrors.MatchingRequestRejected);
        }

        return new TripFare(Math.Round(estimate.Fare.Value, 0, MidpointRounding.AwayFromZero), method);
    }

    public async Task StartMatchingAsync(long tripId, CancellationToken cancellationToken)
    {
        using var response = await SendMatchingRequestAsync(
            () => client.PostAsync($"internal/dispatch/{tripId}", null, cancellationToken), cancellationToken);
    }

    // Quotes are read-only. Matching serializes dispatch by trip ID and reuses any active offer.
    private static async Task<HttpResponseMessage> SendMatchingRequestAsync(
        Func<Task<HttpResponseMessage>> send, CancellationToken cancellationToken)
    {
        const int maxAttempts = 3;
        for (var attempt = 1; ; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var response = await send();
                if (response.IsSuccessStatusCode)
                {
                    return response;
                }

                using (response)
                {
                    response.EnsureSuccessStatusCode();
                }
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested
                && IsTemporaryMatchingFailure(exception, cancellationToken))
            {
                if (attempt == maxAttempts)
                {
                    throw new AppException(TripErrors.MatchingPricingUnavailable);
                }

                var delay = RetryBackoff.GetDelay(TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(400), attempt);
                await Task.Delay(delay, cancellationToken);
            }
            catch (HttpRequestException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new AppException(TripErrors.MatchingRequestRejected);
            }
        }
    }

    private static bool IsTemporaryMatchingFailure(Exception exception, CancellationToken cancellationToken) =>
        exception switch
        {
            HttpRequestException { StatusCode: { } status } => RetryHttp.IsTemporary(status),
            HttpRequestException http => http.HttpRequestError is HttpRequestError.ConnectionError
                or HttpRequestError.NameResolutionError or HttpRequestError.ResponseEnded or HttpRequestError.Unknown,
            OperationCanceledException => !cancellationToken.IsCancellationRequested,
            _ => false
        };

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

    private sealed record PriceEstimate(decimal? Fare, string? Currency, string? PricingMethod);
}
