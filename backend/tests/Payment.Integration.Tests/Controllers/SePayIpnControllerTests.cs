using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using BuildingBlocks.SharedKernel.Exceptions;
using BuildingBlocks.SharedKernel.Retry;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Payment.Application.Features.Checkout;
using Payment.Domain.Enumerators;
using Payment.Domain.Errors;
using Payment.Infrastructure.Data.DataContext;
using Payment.Integration.Tests.Infrastructure;
using Payment.Presentation.Contracts.Responses;
using Xunit;

namespace Payment.Integration.Tests.Controllers;

public sealed class SePayIpnControllerTests
{
    [Theory]
    [InlineData("BANK_TRANSFER", "sandbox-transaction-id")]
    [InlineData("CARD", null)]
    [InlineData("NAPAS_BANK_TRANSFER", "sandbox-transaction-id")]
    public async Task Receive_ValidatesSelectedMethodAndRecordsPaymentOnce(string paymentMethod, string? transactionId)
    {
        const string ipnKey = "sepay-ipn-test-key";
        const string recordId = "sandbox-transaction-record";
        var tripClient = new FakeTripClient();
        using var factory = new PaymentApiFactory();
        using var app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton(new CheckoutOptions
            {
                IpnSecretKey = ipnKey,
                MerchantId = "sandbox-merchant",
                MerchantSecretKey = "sandbox-merchant-key",
                PublicBaseUrl = "https://example.test"
            });
            services.AddSingleton<IPaymentTripClient>(tripClient);
        }));
        using var client = app.CreateClient();
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.EnsureCreatedAsync();
        using var creation = await client.PostAsJsonAsync("/payments", new
        {
            tripId = 100,
            paymentMethod,
            amount = 20000m
        });
        Assert.Equal(HttpStatusCode.Created, creation.StatusCode);
        var checkout = await creation.Content.ReadFromJsonAsync<CreatePaymentResponse>();
        Assert.Equal(paymentMethod, checkout!.PaymentMethod);
        var payment = await db.Payments.SingleAsync();
        Assert.Equal("SEPAY", payment.ProviderCode);
        var invoice = payment.InvoiceNumber!;

        var form = await client.GetStringAsync(checkout.CheckoutUrl!);
        Assert.Contains($"""name="payment_method" value="{paymentMethod}">""", form);
        const string returnPath = "/payments/checkout-return";
        var returnUrl = $"https://example.test/api{returnPath}";
        var signedFields = FormattableString.Invariant(
            $"order_amount=20000,merchant=sandbox-merchant,currency=VND,operation=PURCHASE,order_description=Thanh toan chuyen RideLite {payment.TripId},order_invoice_number={invoice},payment_method={paymentMethod},success_url={returnUrl},error_url={returnUrl},cancel_url={returnUrl}");
        var expectedSignature = Convert.ToBase64String(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes("sandbox-merchant-key"), Encoding.UTF8.GetBytes(signedFields)));
        var signature = Regex.Match(form, """name="signature" value="([^"]+)">""");
        Assert.Equal(expectedSignature, WebUtility.HtmlDecode(signature.Groups[1].Value));
        using var checkoutReturn = await client.GetAsync(returnPath);
        Assert.Equal(HttpStatusCode.OK, checkoutReturn.StatusCode);
        Assert.Equal("text/plain", checkoutReturn.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Quay lại ứng dụng RideLite để kiểm tra trạng thái thanh toán.",
            await checkoutReturn.Content.ReadAsStringAsync());

        using var canceled = await client.PostAsync($"/payments/{payment.Id}/cancel", null);
        Assert.Equal(HttpStatusCode.Conflict, canceled.StatusCode);

        using var unauthorized = await SendAsync(client, "wrong-key", invoice, transactionId, "20000", paymentMethod);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);

        using var wrongAmount = await SendAsync(client, ipnKey, invoice, transactionId, "19999", paymentMethod);
        Assert.Equal(HttpStatusCode.BadRequest, wrongAmount.StatusCode);
        var otherMethod = paymentMethod == "CARD" ? "BANK_TRANSFER" : "CARD";
        using var wrongMethod = await SendAsync(client, ipnKey, invoice, transactionId, "20000", otherMethod);
        Assert.Equal(HttpStatusCode.BadRequest, wrongMethod.StatusCode);
        await db.Entry(payment).ReloadAsync();
        Assert.Equal(PaymentStatus.Pending, payment.Status);

        using var tripUnavailable = await SendAsync(client, ipnKey, invoice, transactionId, "20000.00", paymentMethod);
        Assert.Equal(HttpStatusCode.OK, tripUnavailable.StatusCode);
        await db.Entry(payment).ReloadAsync();
        Assert.Equal(PaymentStatus.Succeeded, payment.Status);
        Assert.Equal(transactionId ?? recordId, payment.ProviderTransactionId);
        Assert.Equal("sandbox-order-id", payment.ProviderOrderId);
        Assert.Equal(recordId, payment.ProviderTransactionRecordId);
        var paidAt = payment.PaidAt;
        var sync = await db.TripPaymentSyncs.AsNoTracking().SingleAsync();
        Assert.Equal(RetryStatus.Pending, sync.Status);
        Assert.Equal(1, sync.Attempts);
        Assert.Equal(RetryResult.TransientFailure, sync.LastResult);
        Assert.NotNull(sync.NextAttemptAt);

        // The worker resumes synchronization without another IPN.
        Assert.Equal((payment.TripId, payment.Id), await tripClient.PaidPayment.Task.WaitAsync(TimeSpan.FromSeconds(8)));
        using var retried = await SendAsync(client, ipnKey, invoice, transactionId, "20000", paymentMethod);
        Assert.Equal(HttpStatusCode.OK, retried.StatusCode);

        using var duplicate = await SendAsync(client, ipnKey, invoice, transactionId, "20000", paymentMethod);
        Assert.Equal(HttpStatusCode.OK, duplicate.StatusCode);
        using var changedOrder = await SendAsync(client, ipnKey, invoice, transactionId, "20000", paymentMethod, "different-order");
        Assert.Equal(HttpStatusCode.Conflict, changedOrder.StatusCode);
        await db.Entry(payment).ReloadAsync();
        Assert.Equal(paidAt, payment.PaidAt);
        Assert.Equal(2, tripClient.Calls);
        Assert.Equal(1, await db.LedgerEntries.CountAsync());
    }

    internal static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, string key, string invoice, string? transactionId, string amount, string paymentMethod,
        string orderId = "sandbox-order-id", string orderAmount = "20000.00")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/payment-notifications/sepay")
        {
            Content = JsonContent.Create(new
            {
                notification_type = "ORDER_PAID",
                order = new
                {
                    order_id = orderId,
                    order_status = "CAPTURED",
                    order_currency = "VND",
                    order_invoice_number = invoice,
                    order_amount = orderAmount
                },
                transaction = new
                {
                    id = "sandbox-transaction-record",
                    transaction_id = transactionId,
                    payment_method = paymentMethod,
                    transaction_type = "PAYMENT",
                    transaction_status = "APPROVED",
                    transaction_currency = "VND",
                    transaction_amount = amount
                }
            })
        };
        request.Headers.Add("X-Secret-Key", key);
        return await client.SendAsync(request);
    }

    private sealed class FakeTripClient : IPaymentTripClient
    {
        private int _calls;
        public int Calls => Volatile.Read(ref _calls);
        public TaskCompletionSource<(long TripId, long PaymentId)> PaidPayment { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<decimal> GetPayableFareAsync(long tripId, CancellationToken cancellationToken) =>
            Task.FromResult(20000m);

        public Task MarkPaidAsync(long tripId, long paymentId, CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref _calls) == 1)
            {
                throw new AppException(PaymentErrors.CheckoutUnavailable);
            }
            PaidPayment.TrySetResult((tripId, paymentId));
            return Task.CompletedTask;
        }
    }
}
