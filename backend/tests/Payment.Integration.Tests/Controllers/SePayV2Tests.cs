using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Payment.Application.Features.Checkout;
using Payment.Application.Features.Checkout.SePayV2;
using Payment.Infrastructure.Data.DataContext;
using Payment.Infrastructure.Services.Messaging;
using Payment.Integration.Tests.Infrastructure;
using Payment.Presentation.Contracts.Responses;
using RideLite.Messaging;
using Xunit;

namespace Payment.Integration.Tests.Controllers;

public sealed class SePayV2Tests
{
    private const string WebhookKey = "v2-test-webhook-key";
    private const string Va = "VA0000190";
    private const string Reference = "BANK-314";
    private static readonly Guid BankAccountId = Guid.NewGuid();
    private static readonly Guid OrderId = Guid.NewGuid();
    private static readonly Guid TransactionId = Guid.NewGuid();

    [Theory]
    [InlineData(false, "succeeded")]
    [InlineData(true, "succeeded")]
    [InlineData(false, "failed")]
    [InlineData(false, "rejected")]
    public async Task BankTransferUsesV2AndOnlyPostsVerifiedProviderEvidence(bool recoverExistingOrder, string resultStatus)
    {
        using var factory = new PaymentApiFactory(enableSePay: true);
        var compensation = resultStatus != "succeeded";
        var refundAmount = compensation ? 50000 : 23000;
        var provider = new Provider(recoverExistingOrder, refundAmount, resultStatus);
        using var app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<CheckoutOptions>();
            services.AddSingleton(new CheckoutOptions
            {
                V2ApiToken = "integration-api-token",
                V2BankAccountId = BankAccountId,
                V2WebhookSecret = WebhookKey,
                MerchantId = "v1-id",
                MerchantSecretKey = "v1-key",
                IpnSecretKey = PaymentApiFactory.IpnSecret,
                PublicBaseUrl = "https://example.test"
            });
            services.AddHttpClient(nameof(ISePayV2Client)).ConfigurePrimaryHttpMessageHandler(() => provider);
        }));
        using var client = app.CreateClient();
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.EnsureCreatedAsync();

        var created = await client.PostAsJsonAsync("/payments", new { tripId = 100, paymentMethod = "BANK_TRANSFER", amount = 50000 });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var payment = (await created.Content.ReadFromJsonAsync<CreatePaymentResponse>())!;
        var card = await client.PostAsJsonAsync("/payments", new { tripId = 101, paymentMethod = "CARD", amount = 60000 });
        Assert.Equal(HttpStatusCode.Created, card.StatusCode);
        var cardPayment = (await card.Content.ReadFromJsonAsync<CreatePaymentResponse>())!;
        Assert.Contains("/v1/checkout/init", await client.GetStringAsync($"/payments/{cardPayment.Id}/checkout"));
        var napas = await client.PostAsJsonAsync("/payments", new { tripId = 102, paymentMethod = "NAPAS_BANK_TRANSFER", amount = 45000 });
        Assert.Equal(HttpStatusCode.Created, napas.StatusCode);
        var napasPayment = (await napas.Content.ReadFromJsonAsync<CreatePaymentResponse>())!;
        Assert.Contains("/v1/checkout/init", await client.GetStringAsync($"/payments/{napasPayment.Id}/checkout"));
        Assert.Contains("vietqr.app", await client.GetStringAsync($"/payments/{payment.Id}/checkout"));
        Assert.Contains(Va, await client.GetStringAsync($"/payments/{payment.Id}/checkout"));
        Assert.Equal(1, provider.OrderAttempts);

        var invoice = (await db.Payments.AsNoTracking().SingleAsync(p => p.Id == payment.Id)).InvoiceNumber!;
        var legacy = await SePayIpnControllerTests.SendAsync(client, PaymentApiFactory.IpnSecret, invoice, "legacy", "50000",
            "BANK_TRANSFER", orderAmount: "50000");
        Assert.Equal(HttpStatusCode.Conflict, legacy.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await NotifyAsync(client, "wrong")).StatusCode);

        provider.OrderPaid = false;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await NotifyAsync(client, WebhookKey)).StatusCode);
        Assert.Empty(await db.LedgerEntries.AsNoTracking().ToListAsync());
        provider.OrderPaid = true;
        Assert.Equal(HttpStatusCode.OK, (await NotifyAsync(client, WebhookKey)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await NotifyAsync(client, WebhookKey)).StatusCode);
        var collection = await db.LedgerEntries.AsNoTracking().SingleAsync();
        Assert.Equal("SEPAY_CLEARING", collection.DebitAccount);

        var compensationId = Guid.NewGuid();
        long refundId;
        if (compensation)
        {
            var handler = ActivatorUtilities.CreateInstance<PaymentEventHandler>(scope.ServiceProvider);
            await using var transaction = await db.Database.BeginTransactionAsync();
            await handler.HandleAsync(OutboxMessage.Create(RideEventNames.CompensationRequested, 100,
                new CompensationRequested(compensationId, payment.Id, refundAmount)), default);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            refundId = (await db.Refunds.AsNoTracking().SingleAsync()).Id;
        }
        else
        {
            using var createdRefund = await client.PostAsJsonAsync("/refunds",
                new { paymentId = payment.Id, amount = refundAmount, idempotencyKey = "partial" });
            Assert.Equal(HttpStatusCode.Created, createdRefund.StatusCode);
            refundId = (await createdRefund.Content.ReadFromJsonAsync<CreateRefundResponse>())!.Id;
        }
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"/refunds/{refundId}/process", null)).StatusCode);
        var path = $"/refunds/{refundId}/reconcile-sepay-v2";
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsync(path, null)).StatusCode);
        Assert.Equal(1, await db.LedgerEntries.CountAsync());
        var done = await client.PostAsync(path, null);
        Assert.Equal(HttpStatusCode.OK, done.StatusCode);
        var completed = (await done.Content.ReadFromJsonAsync<CompleteRefundResponse>())!;
        Assert.Equal("SePayBankRefund", completed.ConfirmationSource);
        Assert.Equal(resultStatus, completed.ProviderConfirmationStatus);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync(path, null)).StatusCode);
        Assert.Equal(1, provider.RefundAttempts);
        Assert.Equal(1, provider.RefundReads);
        if (compensation)
        {
            Assert.Equal("Failed", completed.Status);
            Assert.Equal(1, await db.LedgerEntries.CountAsync());
            var failed = await db.Outbox.SingleAsync(row => row.Name == RideEventNames.CompensationRefundFailed);
            Assert.Equal(new CompensationRefund(compensationId, payment.Id, refundId, refundAmount),
                failed.Read<CompensationRefund>());
            Assert.False(await db.Outbox.AnyAsync(row => row.Name == RideEventNames.CompensationRefundSettled));
            return;
        }

        var reversal = await db.LedgerEntries.AsNoTracking().SingleAsync(entry => entry.RefundId == refundId);
        Assert.Equal(23000, reversal.Amount);
        Assert.Equal("SEPAY_CLEARING", reversal.CreditAccount);
    }

    private static Task<HttpResponseMessage> NotifyAsync(HttpClient client, string secret)
    {
        var body = JsonSerializer.Serialize(new { transferType = "in", subAccount = Va, transferAmount = 50000, referenceCode = Reference });
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(timestamp + "." + body));
        var request = new HttpRequestMessage(HttpMethod.Post, "/payment-notifications/sepay-v2")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        request.Headers.Add("X-SePay-Timestamp", timestamp);
        request.Headers.Add("X-SePay-Signature", "sha256=" + Convert.ToHexStringLower(hash));
        return client.SendAsync(request);
    }

    private sealed class Provider(bool recoverExistingOrder, int refundAmount, string resultStatus) : HttpMessageHandler
    {
        private string? _orderCode;
        public int OrderAttempts { get; private set; }
        public int RefundAttempts { get; private set; }
        public int RefundReads { get; private set; }
        public bool OrderPaid { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal("userapi-sandbox.sepay.vn", request.RequestUri!.Host);
            Assert.Equal("Bearer integration-api-token", request.Headers.Authorization?.ToString());
            var orders = $"/v2/bank-accounts/{BankAccountId}/orders";
            var refundPath = $"/v2/bank-accounts/{BankAccountId}/refunds/RF-DEMO";
            var path = request.RequestUri.AbsolutePath;
            if (path == orders && request.Method == HttpMethod.Post)
            {
                OrderAttempts++;
                var json = await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken);
                Assert.Equal(50000, json.GetProperty("amount").GetInt64());
                _orderCode = json.GetProperty("order_code").GetString();
                Assert.Matches("^RID[A-F0-9]{12}$", _orderCode!);
                // Reproduce the response when the first attempt created an order but the response was lost.
                return recoverExistingOrder
                    ? new HttpResponseMessage(HttpStatusCode.Conflict)
                    : new HttpResponseMessage(HttpStatusCode.Created)
                    {
                        Content = JsonContent.Create(new { status = "success", data = new { id = OrderId,
                            order_code = _orderCode, amount = 50000, status = "Pending", bank_name = "VietinBank",
                            va_number = Va, qr_code_url = $"https://vietqr.app/img?acc={Va}&bank=VietinBank&amount=50000" } })
                    };
            }
            if (path == orders)
            {
                Assert.Equal(HttpMethod.Get, request.Method);
                return Wrap(new[] { Order() });
            }
            if (path == $"{orders}/{OrderId}")
            {
                return Wrap(Order());
            }
            if (path == "/v2/transactions")
            {
                Assert.Contains($"reference_number={Reference}", request.RequestUri.Query);
                return Wrap(new[] { new { id = TransactionId, bank_account_id = BankAccountId, va = Va,
                    transfer_type = "in", reference_number = Reference, amount_in = 50000 } });
            }
            if (path == $"{orders}/{OrderId}/refund")
            {
                RefundAttempts++;
                Assert.StartsWith("ridelite-", Assert.Single(request.Headers.GetValues("X-Idempotency-Key")));
                var json = await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken);
                Assert.Equal(refundAmount, json.GetProperty("refund_amount").GetInt64());
                Assert.Equal(TransactionId, json.GetProperty("transaction_id").GetGuid());
                return Wrap(Refund("pending"));
            }
            Assert.Equal(refundPath, path);
            RefundReads++;
            return Wrap(Refund(resultStatus));
        }

        private object Order() => new { id = OrderId, order_code = _orderCode, amount = 50000,
            status = OrderPaid ? "Paid" : "Pending", paid_amount = OrderPaid ? 50000 : 0, bank_name = "VietinBank",
            va = new[] { new { va_number = Va, amount = 50000, status = OrderPaid ? "Paid" : "Unpaid" } } };

        private object Refund(string status) => new { refund_id = "RF-DEMO", order_type = "va_order",
            order_id = OrderId, transaction_id = TransactionId, amount = refundAmount, currency = "VND", status };

        private static HttpResponseMessage Wrap(object data) => new(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new { status = "success", data })
        };
    }
}
