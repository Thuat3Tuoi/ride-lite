using System.Net;
using System.Net.Http.Json;
using BuildingBlocks.SharedKernel.Exceptions;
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
        catch (Exception exception) when (IsTripUnavailable(exception, cancellationToken))
        {
            throw new AppException(PaymentErrors.CheckoutUnavailable);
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

            if (response.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.BadRequest or HttpStatusCode.NotFound)
            {
                throw new AppException(PaymentErrors.InvalidCheckoutState);
            }

            response.EnsureSuccessStatusCode();
        }
        catch (Exception exception) when (IsTripUnavailable(exception, cancellationToken))
        {
            throw new AppException(PaymentErrors.CheckoutUnavailable);
        }
    }

    private static bool IsTripUnavailable(Exception exception, CancellationToken cancellationToken) =>
        exception is HttpRequestException or System.Text.Json.JsonException
        || exception is OperationCanceledException && !cancellationToken.IsCancellationRequested;

    private sealed record TripFare(decimal Cost, string Status);
}
