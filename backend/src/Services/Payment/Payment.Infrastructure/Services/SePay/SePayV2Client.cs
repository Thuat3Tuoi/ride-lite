using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BuildingBlocks.SharedKernel.Exceptions;
using Payment.Application.Features.Checkout;
using Payment.Application.Features.Checkout.SePayV2;
using Payment.Domain.Errors;

namespace Payment.Infrastructure.Services.SePay;

public sealed class SePayV2Client(HttpClient client, CheckoutOptions options) : ISePayV2Client
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    public async Task<SePayV2Order> OpenOrderAsync(Guid bankAccountId, string code, long amount,
        CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        var token = deadline.Token;
        try
        {
            var path = $"bank-accounts/{bankAccountId}/orders";
            using var request = new HttpRequestMessage(HttpMethod.Post, path)
            {
                Content = JsonContent.Create(new { OrderCode = code, Amount = amount, WithQrcode = "1",
                    Tid = NullIfEmpty(options.V2TerminalId), VaPrefix = NullIfEmpty(options.V2VaPrefix) }, options: Json)
            };
            using var response = await SendAsync(request, token);
            if (response.StatusCode != HttpStatusCode.Conflict)
            {
                return (await ReadAsync<SePayV2Order>(response, token)).Data;
            }

            // The order code survives retries, including a timeout after SePay accepted the order.
            for (var page = 1; ; page++)
            {
                var list = await GetAsync<SePayV2Order[]>($"{path}?page={page}&per_page=100", token);
                var match = list.Data.SingleOrDefault(order => order.OrderCode == code);
                if (match is not null)
                {
                    return match;
                }
                if (list.Meta?.Pagination?.HasMore != true)
                {
                    throw new AppException(PaymentErrors.CheckoutUnavailable);
                }
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new AppException(PaymentErrors.CheckoutUnavailable);
        }
    }

    public async Task<SePayV2Order> GetOrderAsync(Guid bankAccountId, Guid orderId, CancellationToken cancellationToken) =>
        (await GetAsync<SePayV2Order>($"bank-accounts/{bankAccountId}/orders/{orderId}", cancellationToken)).Data;

    public async Task<SePayV2Transaction[]> FindIncomingAsync(Guid bankAccountId, string reference,
        CancellationToken cancellationToken) =>
        (await GetAsync<SePayV2Transaction[]>($"transactions?bank_account_id={bankAccountId}&transfer_type=in"
            + $"&reference_number={Uri.EscapeDataString(reference)}&per_page=100", cancellationToken)).Data;

    public async Task<SePayV2Refund> SubmitRefundAsync(Guid bankAccountId, Guid orderId, Guid transactionId,
        long amount, string key, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"bank-accounts/{bankAccountId}/orders/{orderId}/refund")
        {
            Content = JsonContent.Create(new { RefundAmount = amount, TransactionId = transactionId }, options: Json)
        };
        request.Headers.Add("X-Idempotency-Key", key);
        using var response = await SendAsync(request, cancellationToken);
        if (response.StatusCode is HttpStatusCode.UnprocessableEntity or HttpStatusCode.Conflict or HttpStatusCode.NotFound)
        {
            throw new AppException(PaymentErrors.SePayV2RefundRejected);
        }

        return (await ReadAsync<SePayV2Refund>(response, cancellationToken)).Data;
    }

    public async Task<SePayV2Refund> GetRefundAsync(Guid bankAccountId, string reference, CancellationToken cancellationToken) =>
        (await GetAsync<SePayV2Refund>($"bank-accounts/{bankAccountId}/refunds/{Uri.EscapeDataString(reference)}",
            cancellationToken)).Data;

    private async Task<Envelope<T>> GetAsync<T>(string path, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        using var response = await SendAsync(request, cancellationToken);
        return await ReadAsync<T>(response, cancellationToken);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(options.V2ApiToken))
        {
            throw new AppException(PaymentErrors.CheckoutUnavailable);
        }
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.V2ApiToken);
        try
        {
            return await client.SendAsync(request, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException
            || ex is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new AppException(PaymentErrors.CheckoutUnavailable);
        }
    }

    private static async Task<Envelope<T>> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (!response.IsSuccessStatusCode)
        {
            throw new AppException(PaymentErrors.CheckoutUnavailable);
        }
        try
        {
            var body = await response.Content.ReadFromJsonAsync<Envelope<T>>(Json, cancellationToken);
            return body is { Status: "success", Data: not null }
                ? body
                : throw new AppException(PaymentErrors.CheckoutUnavailable);
        }
        catch (JsonException)
        {
            throw new AppException(PaymentErrors.CheckoutUnavailable);
        }
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    private sealed record Envelope<T>(string? Status, T Data, Metadata? Meta);
    private sealed record Metadata(Pagination? Pagination);
    private sealed record Pagination(bool HasMore);
}
