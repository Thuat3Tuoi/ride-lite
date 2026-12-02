using System.Net;
using System.Net.Http.Json;
using BuildingBlocks.SharedKernel.Exceptions;
using BuildingBlocks.SharedKernel.Retry;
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
        catch (Exception exception) when (RetryHttp.IsTemporary(exception, cancellationToken))
        {
            throw new AppException(TripErrors.PaymentServiceUnavailable);
        }
        catch (HttpRequestException)
        {
            throw new AppException(TripErrors.PaymentCheckoutRejected);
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
            var existing = await FindCheckoutAsync(tripId, idempotencyKey, cancellationToken);
            if (existing is not null)
            {
                return VerifyCheckout(existing, tripId, paymentMethod, amount);
            }

            using var response = await client.PostAsJsonAsync(
                "payments", new { tripId, paymentMethod, amount, idempotencyKey }, cancellationToken);

            if (response.StatusCode == HttpStatusCode.Conflict)
            {
                existing = await FindCheckoutAsync(tripId, idempotencyKey, cancellationToken)
                    ?? throw new AppException(TripErrors.PaymentCheckoutConflict);
                return VerifyCheckout(existing, tripId, paymentMethod, amount);
            }

            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<Checkout>(cancellationToken) is { } created
                ? VerifyCheckout(created, tripId, paymentMethod, amount)
                : throw new AppException(TripErrors.PaymentServiceUnavailable);
        }
        catch (Exception exception) when (RetryHttp.IsTemporary(exception, cancellationToken))
        {
            throw new AppException(TripErrors.PaymentServiceUnavailable);
        }
        catch (HttpRequestException)
        {
            throw new AppException(TripErrors.PaymentCheckoutRejected);
        }
    }

    private async Task<Checkout?> FindCheckoutAsync(long tripId, string key, CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync($"internal/payment-checkouts/{tripId}?idempotencyKey={key}", cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<Checkout>(cancellationToken)
            ?? throw new AppException(TripErrors.PaymentServiceUnavailable);
    }

    private static TripCheckout VerifyCheckout(Checkout checkout, long tripId, string method, decimal amount)
    {
        if (checkout is { Id: > 0, Status: "Pending" or "Processing" or "Succeeded" }
            && checkout.TripId == tripId && checkout.PaymentMethod == method && checkout.Amount == amount)
        {
            return new TripCheckout(checkout.Id, checkout.Status is "Pending" or "Processing");
        }

        throw new AppException(TripErrors.PaymentCheckoutConflict);
    }

    private sealed record PaymentMethod(string Code);

    private sealed record Checkout(long Id, long TripId, string PaymentMethod, decimal Amount, string Status);
}
