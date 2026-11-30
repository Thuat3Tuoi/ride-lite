using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BuildingBlocks.SharedKernel.Exceptions;
using Trip.Application.Abstractions.Payment;
using Trip.Domain.Errors;

namespace Trip.Infrastructure.Services.Payment;

public sealed class TripPaymentClient(HttpClient client) : ITripPaymentClient
{
    public async Task<bool> IsMethodAvailableAsync(string paymentMethod, CancellationToken cancellationToken)
    {
        try
        {
            var methods = await client.GetFromJsonAsync<PaymentMethod[]>("payment-methods", cancellationToken)
                ?? throw new AppException(TripErrors.PaymentServiceUnavailable);
            return methods.Any(method => string.Equals(method.Code, paymentMethod, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception exception) when (IsServiceUnavailable(exception, cancellationToken))
        {
            throw new AppException(TripErrors.PaymentServiceUnavailable);
        }
    }

    public async Task<TripCheckout> StartCheckoutAsync(
        long tripId,
        string paymentMethod,
        decimal amount,
        Guid attemptId,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = $"trip-checkout-{attemptId:N}";

        try
        {
            using var response = await client.PostAsJsonAsync(
                "payments", new { tripId, paymentMethod, amount, idempotencyKey }, cancellationToken);

            if (response.StatusCode == HttpStatusCode.Conflict)
            {
                using var lookup = await client.GetAsync($"payments?tripId={tripId}", cancellationToken);
                if (lookup.StatusCode == HttpStatusCode.NotFound)
                {
                    throw new AppException(TripErrors.PaymentCheckoutConflict);
                }

                lookup.EnsureSuccessStatusCode();
                var existing = await lookup.Content.ReadFromJsonAsync<Checkout>(cancellationToken);
                if (existing is { Id: > 0, Status: "Pending" or "Processing" or "Succeeded" }
                    && existing.TripId == tripId && existing.Amount == amount
                    && existing.PaymentMethod == paymentMethod)
                {
                    return existing.ToTripCheckout();
                }

                throw new AppException(TripErrors.PaymentCheckoutConflict);
            }

            response.EnsureSuccessStatusCode();
            var created = await response.Content.ReadFromJsonAsync<Checkout>(cancellationToken);
            return created is { Id: > 0, Status: "Pending" } && created.TripId == tripId
                && created.Amount == amount && created.PaymentMethod == paymentMethod
                ? created.ToTripCheckout()
                : throw new AppException(TripErrors.PaymentServiceUnavailable);
        }
        catch (Exception exception) when (IsServiceUnavailable(exception, cancellationToken))
        {
            throw new AppException(TripErrors.PaymentServiceUnavailable);
        }
    }

    private static bool IsServiceUnavailable(Exception exception, CancellationToken cancellationToken) =>
        exception is HttpRequestException or JsonException
        || exception is OperationCanceledException && !cancellationToken.IsCancellationRequested;

    private sealed record PaymentMethod(string Code);

    private sealed record Checkout(long Id, long TripId, string PaymentMethod, decimal Amount, string Status)
    {
        public TripCheckout ToTripCheckout() => new(Id, Status is "Pending" or "Processing");
    }
}
