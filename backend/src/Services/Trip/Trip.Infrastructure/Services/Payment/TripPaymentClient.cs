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

    private sealed record PaymentMethod(string Code);
}
