using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Payment.Application.Features.Checkout;
using Payment.Domain.Enumerators;
using Payment.Infrastructure.Data.DataContext;
using Payment.Integration.Tests.Infrastructure;
using Payment.Presentation.Contracts.Requests;
using Payment.Presentation.Contracts.Responses;
using Xunit;

namespace Payment.Integration.Tests.Controllers;

public sealed class RefundsControllerTests
{
    private static async Task<long> CreateTestPaymentAsync(HttpClient client, bool confirm = true)
    {
        var paymentRequest = new CreatePaymentRequest
        {
            TripId = 200,
            PaymentMethod = "CASH",
            Amount = 100000m,
            IdempotencyKey = Guid.NewGuid().ToString()
        };

        using var response = await client.PostAsJsonAsync("/payments", paymentRequest);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<CreatePaymentResponse>();
        var paymentId = result!.Id;
        if (confirm)
        {
            using var confirmation = await client.PostAsync($"/payments/{paymentId}/confirm-cash", null);
            Assert.Equal(HttpStatusCode.OK, confirmation.StatusCode);
        }
        return paymentId;
    }

    [Fact]
    public async Task CreateRefund_RequiresSuccessfulPaymentAndReservesRemainingBalance()
    {
        using var factory = new PaymentApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();
        var paymentId = await CreateTestPaymentAsync(client, confirm: false);

        using var missingPayment = await client.PostAsJsonAsync("/refunds",
            new { paymentId = paymentId + 1, amount = 60000m, idempotencyKey = "refund-missing" });
        Assert.Equal(HttpStatusCode.NotFound, missingPayment.StatusCode);
        using var unpaid = await client.PostAsJsonAsync("/refunds",
            new { paymentId, amount = 60000m, idempotencyKey = "refund-first" });
        Assert.Equal(HttpStatusCode.Conflict, unpaid.StatusCode);

        using var confirmation = await client.PostAsync($"/payments/{paymentId}/confirm-cash", null);
        Assert.Equal(HttpStatusCode.OK, confirmation.StatusCode);
        using var first = await client.PostAsJsonAsync("/refunds",
            new { paymentId, amount = 60000m, idempotencyKey = "refund-first" });
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var refund = await first.Content.ReadFromJsonAsync<CreateRefundResponse>();
        var refundPath = $"/refunds/{refund!.Id}";

        using var invalidTransition = await client.PostAsJsonAsync(refundPath + "/complete",
            new { providerRefundId = "operator-receipt" });
        Assert.Equal(HttpStatusCode.Conflict, invalidTransition.StatusCode);
        using var overLimit = await client.PostAsJsonAsync("/refunds",
            new { paymentId, amount = 40000.01m, idempotencyKey = "refund-balance" });
        Assert.Equal(HttpStatusCode.Conflict, overLimit.StatusCode);

        using var processing = await client.PostAsync(refundPath + "/process", null);
        Assert.Equal(HttpStatusCode.OK, processing.StatusCode);
        using var completed = await client.PostAsJsonAsync(refundPath + "/complete",
            new { providerRefundId = "operator-receipt" });
        Assert.Equal(HttpStatusCode.OK, completed.StatusCode);
        var receipt = await completed.Content.ReadFromJsonAsync<CompleteRefundResponse>();
        Assert.Equal("operator-receipt", receipt!.ProviderRefundId);
        Assert.Equal(nameof(RefundConfirmationSource.OperatorCashReceipt), receipt.ConfirmationSource);
        using var exactBalance = await client.PostAsJsonAsync("/refunds",
            new { paymentId, amount = 40000m, idempotencyKey = "refund-balance" });
        Assert.Equal(HttpStatusCode.Created, exactBalance.StatusCode);
    }

    [Fact]
    public async Task ConfirmSePayVoid_RequiresProviderReversalAndPostsOnce()
    {
        const decimal amount = 50_000m;
        var sepay = new SePayOrderEndpoint();
        using var factory = new PaymentApiFactory(enableSePay: true);
        using var app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddHttpClient(nameof(ISePayOrderReader)).ConfigurePrimaryHttpMessageHandler(() => sepay)));
        using var client = app.CreateClient();
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.EnsureCreatedAsync();

        using var checkout = await client.PostAsJsonAsync("/payments", new { tripId = 100, paymentMethod = "CARD", amount });
        Assert.Equal(HttpStatusCode.Created, checkout.StatusCode);
        var payment = await db.Payments.AsNoTracking().SingleAsync();
        var invoice = payment.InvoiceNumber!;
        using var paid = await SePayIpnControllerTests.SendAsync(client, PaymentApiFactory.IpnSecret, invoice, null, "50000", "CARD",
            orderAmount: "50000");
        Assert.Equal(HttpStatusCode.OK, paid.StatusCode);

        using var created = await client.PostAsJsonAsync("/refunds", new { paymentId = payment.Id, amount, idempotencyKey = "sepay-void" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var refund = (await created.Content.ReadFromJsonAsync<CreateRefundResponse>())!;
        var path = $"/refunds/{refund.Id}";
        using var processing = await client.PostAsync(path + "/process", null);
        Assert.Equal(HttpStatusCode.OK, processing.StatusCode);
        using var manual = await client.PostAsJsonAsync(path + "/complete", new { providerRefundId = "manual-reference" });
        Assert.Equal(HttpStatusCode.Conflict, manual.StatusCode);

        var charge = new SePayTransaction("sandbox-transaction-record", null, "PAYMENT",
            TransactionStatus: "APPROVED", PaymentMethod: "CARD", TransactionCurrency: "VND", TransactionAmount: amount);
        var reversal = charge with { Id = "sandbox-reversal-record", TransactionType = "VOID", TransactionAmount = -amount };
        sepay.ExpectedInvoice = invoice;
        sepay.ResponseStatus = HttpStatusCode.InternalServerError;
        using var unavailable = await client.PostAsync(path + "/confirm-sepay-void", null);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, unavailable.StatusCode);
        sepay.ResponseStatus = HttpStatusCode.OK;
        sepay.Order = new SePayOrder("sandbox-order-id", invoice, "CAPTURED", "VND", amount, [charge]);
        using var unconfirmed = await client.PostAsync(path + "/confirm-sepay-void", null);
        Assert.Equal(HttpStatusCode.Conflict, unconfirmed.StatusCode);
        sepay.Order = sepay.Order with { Transactions = [charge, reversal with { TransactionAmount = -1m }] };
        using var wrongAmount = await client.PostAsync(path + "/confirm-sepay-void", null);
        Assert.Equal(HttpStatusCode.Conflict, wrongAmount.StatusCode);
        Assert.Equal(RefundStatus.Processing, (await db.Refunds.AsNoTracking().SingleAsync()).Status);
        Assert.False(await db.LedgerEntries.AnyAsync(entry => entry.RefundId == refund.Id));

        sepay.Order = sepay.Order with { OrderStatus = "CANCELLED", Transactions = [charge, reversal] };
        using var confirmed = await client.PostAsync(path + "/confirm-sepay-void", null);
        Assert.True(confirmed.StatusCode == HttpStatusCode.OK, await confirmed.Content.ReadAsStringAsync());
        var result = (await confirmed.Content.ReadFromJsonAsync<CompleteRefundResponse>())!;
        Assert.Equal("Succeeded", result.Status);
        Assert.Equal("sandbox-reversal-record", result.ProviderRefundId);
        Assert.Equal(nameof(RefundConfirmationSource.SePayCardVoid), result.ConfirmationSource);
        Assert.Equal("APPROVED", result.ProviderConfirmationStatus);

        var readsAfterConfirmation = sepay.Reads;
        using var replay = await client.PostAsync(path + "/confirm-sepay-void", null);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(result, await replay.Content.ReadFromJsonAsync<CompleteRefundResponse>());
        Assert.Equal(readsAfterConfirmation, sepay.Reads);
        var entry = await db.LedgerEntries.SingleAsync(item => item.RefundId == refund.Id);
        Assert.Equal(amount, entry.Amount);
    }

    [Fact]
    public async Task CreateRefund_ValidRequest_Returns201()
    {
        // Arrange
        using var factory = new PaymentApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        var paymentId = await CreateTestPaymentAsync(client);

        var request = new CreateRefundRequest
        {
            PaymentId = paymentId,
            Amount = 30000m,
            IdempotencyKey = "ref-idem-valid-201",
            Reason = "Trip canceled by driver"
        };

        // Act
        var response = await client.PostAsJsonAsync("/refunds", request);

        // Assert HTTP response
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<CreateRefundResponse>();
        Assert.NotNull(result);
        Assert.True(result.Id > 0);
        Assert.Equal(paymentId, result.PaymentId);
        Assert.Equal(30000m, result.Amount);
        Assert.Equal("Pending", result.Status);
        Assert.Equal("ref-idem-valid-201", result.IdempotencyKey);

        // Assert database
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var refund = await db.Refunds.SingleAsync(r => r.Id == result.Id);
        Assert.Equal(paymentId, refund.PaymentId);
        Assert.Equal(30000m, refund.Amount);
        Assert.Equal(RefundStatus.Pending, refund.Status);
    }

    [Fact]
    public async Task CreateRefund_DuplicateIdempotencyKey_Returns409()
    {
        // Arrange
        using var factory = new PaymentApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        var paymentId = await CreateTestPaymentAsync(client);

        var request = new CreateRefundRequest
        {
            PaymentId = paymentId,
            Amount = 20000m,
            IdempotencyKey = "dup-refund-idem-key",
            Reason = "Duplicate test"
        };

        // Tạo lần đầu
        var firstResponse = await client.PostAsJsonAsync("/refunds", request);
        Assert.Equal(HttpStatusCode.Created, firstResponse.StatusCode);

        // Tạo lại bằng cùng idempotency key
        var secondResponse = await client.PostAsJsonAsync("/refunds", request);
        Assert.Equal(HttpStatusCode.Conflict, secondResponse.StatusCode);

        // Database chỉ có 1 record refund
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(1, await db.Refunds.CountAsync(r => r.IdempotencyKey == "dup-refund-idem-key"));
    }

    [Fact]
    public async Task GetRefundById_ExistingRefund_Returns200()
    {
        // Arrange
        using var factory = new PaymentApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        var paymentId = await CreateTestPaymentAsync(client);

        var request = new CreateRefundRequest
        {
            PaymentId = paymentId,
            Amount = 15000m,
            IdempotencyKey = "get-refund-key",
            Reason = "Partial refund"
        };

        var createResponse = await client.PostAsJsonAsync("/refunds", request);
        var created = await createResponse.Content.ReadFromJsonAsync<CreateRefundResponse>();
        Assert.NotNull(created);

        // Act
        var getResponse = await client.GetAsync($"/refunds/{created.Id}");

        // Assert
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        var refund = await getResponse.Content.ReadFromJsonAsync<RefundResponse>();
        Assert.NotNull(refund);
        Assert.Equal(created.Id, refund.Id);
        Assert.Equal(paymentId, refund.PaymentId);
        Assert.Equal(15000m, refund.Amount);
    }

    [Fact]
    public async Task GetRefundById_NonExisting_Returns404()
    {
        // Arrange
        using var factory = new PaymentApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        // Act
        var response = await client.GetAsync("/refunds/9999");

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private sealed class SePayOrderEndpoint : HttpMessageHandler
    {
        private static readonly JsonSerializerOptions ProviderJson = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            NumberHandling = JsonNumberHandling.WriteAsString
        };
        public string? ExpectedInvoice { get; set; }
        public HttpStatusCode ResponseStatus { get; set; }
        public SePayOrder? Order { get; set; }
        public int Reads { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal($"https://pgapi-sandbox.sepay.vn/v1/order/detail/{ExpectedInvoice}", request.RequestUri?.AbsoluteUri);
            Assert.Equal("Basic", request.Headers.Authorization?.Scheme);
            Reads++;
            return Task.FromResult(new HttpResponseMessage(ResponseStatus)
            {
                Content = JsonContent.Create(new { data = Order }, options: ProviderJson)
            });
        }
    }
}

