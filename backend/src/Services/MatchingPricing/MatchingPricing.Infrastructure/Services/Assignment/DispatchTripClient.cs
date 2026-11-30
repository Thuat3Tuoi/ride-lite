using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BuildingBlocks.SharedKernel.Exceptions;
using MatchingPricing.Application.Features.Assignment;
using MatchingPricing.Domain.Errors;

namespace MatchingPricing.Infrastructure.Services.Assignment;

public sealed class DispatchTripClient(HttpClient client) : IDispatchTripClient
{
    public async Task<DispatchTrip?> GetTripAsync(long tripId, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await client.GetAsync($"trips/{tripId}", cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<DispatchTrip>(cancellationToken)
                ?? throw new AppException(MatchingPricingErrors.TripServiceUnavailable);
        }
        catch (Exception exception) when (IsTripUnavailable(exception, cancellationToken))
        {
            throw new AppException(MatchingPricingErrors.TripServiceUnavailable);
        }
    }

    public Task MarkNoDriverAsync(long tripId, CancellationToken cancellationToken)
    {
        return PostTripActionAsync($"trips/{tripId}/no-driver", null, cancellationToken);
    }

    public Task AcceptDriverAsync(long tripId, long driverId, CancellationToken cancellationToken)
    {
        return PostTripActionAsync($"trips/{tripId}/accept-driver", JsonContent.Create(new { driverId }), cancellationToken);
    }

    private async Task PostTripActionAsync(string path, HttpContent? content, CancellationToken cancellationToken)
    {
        using (content)
        {
            try
            {
                using var response = await client.PostAsync(path, content, cancellationToken);
                if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict or HttpStatusCode.NotFound)
                {
                    throw new AppException(MatchingPricingErrors.TripNotSearching);
                }

                response.EnsureSuccessStatusCode();
            }
            catch (Exception exception) when (IsTripUnavailable(exception, cancellationToken))
            {
                throw new AppException(MatchingPricingErrors.TripServiceUnavailable);
            }
        }
    }

    private static bool IsTripUnavailable(Exception exception, CancellationToken cancellationToken) =>
        exception is HttpRequestException or JsonException
        || exception is OperationCanceledException && !cancellationToken.IsCancellationRequested;
}
