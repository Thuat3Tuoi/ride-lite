using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using BuildingBlocks.SharedKernel.Exceptions;
using Payment.Application.Features.Checkout;
using Payment.Domain.Errors;

namespace Payment.Infrastructure.Services.SePay;

public sealed class SePayOrderReader(HttpClient client, CheckoutOptions options) : ISePayOrderReader
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    public async Task<SePayOrder?> GetOrderAsync(string orderReference, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(options.MerchantId) || string.IsNullOrWhiteSpace(options.MerchantSecretKey))
        {
            throw new AppException(PaymentErrors.CheckoutUnavailable);
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, $"v1/order/detail/{Uri.EscapeDataString(orderReference)}");
        var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{options.MerchantId}:{options.MerchantSecretKey}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);

        try
        {
            using var response = await client.SendAsync(request, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<Envelope>(JsonOptions, cancellationToken))?.Data
                ?? throw new AppException(PaymentErrors.CheckoutUnavailable);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException
            || exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new AppException(PaymentErrors.CheckoutUnavailable);
        }
    }

    private sealed record Envelope(SePayOrder? Data);
}
