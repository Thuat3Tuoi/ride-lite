using System.Net;
using System.Net.Http.Json;
using BuildingBlocks.SharedKernel.Exceptions;
using BuildingBlocks.SharedKernel.Retry;
using Payment.Application.Features.Checkout;
using Payment.Domain.Errors;

namespace Payment.Infrastructure.Services.Trip;

public sealed class PaymentTripClient(HttpClient client) : IPaymentTripClient
{
    public async Task<decimal> GetPayableFareAsync(long tripId, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await client.GetAsync($"trips/{tripId}", cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                throw new AppException(PaymentErrors.InvalidTripId);
            }

            response.EnsureSuccessStatusCode();
            var trip = await response.Content.ReadFromJsonAsync<TripFare>(cancellationToken);
            if (trip?.Status != "PAYMENT_PENDING")
            {
                throw new AppException(PaymentErrors.InvalidCheckoutState);
            }

            return trip.Cost;
        }
        catch (Exception exception) when (RetryHttp.IsTemporary(exception, cancellationToken))
        {
            throw new AppException(PaymentErrors.CheckoutUnavailable);
        }
        catch (HttpRequestException)
        {
            throw new AppException(PaymentErrors.InvalidCheckoutState);
        }
    }

    public async Task MarkPaidAsync(long tripId, long paymentId, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await client.PostAsJsonAsync(
                $"trips/{tripId}/mark-paid",
                new { paymentId },
                cancellationToken);

            if (response.StatusCode == HttpStatusCode.Conflict
                && response.Content.Headers.ContentType?.MediaType == "application/json"
                && (await response.Content.ReadFromJsonAsync<TripError>(cancellationToken))?.Code == 1012)
            {
                throw new AppException(PaymentErrors.CheckoutUnavailable);
            }

            response.EnsureSuccessStatusCode();
        }
        catch (Exception exception) when (RetryHttp.IsTemporary(exception, cancellationToken))
        {
            throw new AppException(PaymentErrors.CheckoutUnavailable);
        }
        catch (HttpRequestException)
        {
            throw new AppException(PaymentErrors.InvalidCheckoutState);
        }
    }

    private sealed record TripFare(decimal Cost, string Status);
    private sealed record TripError(int Code);
}
