using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Payment.Infrastructure.Data.DataContext;
using Payment.Integration.Tests.Infrastructure;
using Payment.Presentation.Contracts.Responses;

namespace Payment.Integration.Tests.Controllers;

public sealed class SettlementLedgerTests
{
    [Fact]
    public async Task CashAndPartialRefund_WriteBalancedEntriesOnlyOnce()
    {
        using var factory = new PaymentApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();
        var paymentId = await CreatePaymentAsync(client);
        var cashPath = $"/payments/{paymentId}/confirm-cash";
        var collectionRequest = new { paymentId, amount = 37881m, debitAccount = "CASH_CLEARING", creditAccount = "TRIP_REVENUE" };

        using var premature = await client.PostAsJsonAsync("/payment-ledger-entries", collectionRequest);
        Assert.Equal(HttpStatusCode.NotFound, premature.StatusCode);
        using var cash = await client.PostAsync(cashPath, null);
        using var cashReplay = await client.PostAsync(cashPath, null);
        Assert.Equal(HttpStatusCode.OK, cash.StatusCode);
        Assert.Equal(HttpStatusCode.OK, cashReplay.StatusCode);

        var refundId = await CreateProcessingRefundAsync(client, paymentId);
        var refundPath = $"/refunds/{refundId}/complete";
        var refundReceipt = new { providerRefundId = "cash-refund-receipt" };
        using var refund = await client.PostAsJsonAsync(refundPath, refundReceipt);
        using var refundReplay = await client.PostAsJsonAsync(refundPath, refundReceipt);
        Assert.Equal(HttpStatusCode.OK, refund.StatusCode);
        Assert.Equal(HttpStatusCode.OK, refundReplay.StatusCode);
        Assert.Equal(await refund.Content.ReadFromJsonAsync<CompleteRefundResponse>(),
            await refundReplay.Content.ReadFromJsonAsync<CompleteRefundResponse>());
        using var differentRefundReceipt = await client.PostAsJsonAsync(refundPath, new { providerRefundId = "different" });
        Assert.Equal(HttpStatusCode.Conflict, differentRefundReceipt.StatusCode);

        var entries = await client.GetFromJsonAsync<LedgerEntryResponse[]>($"/payment-ledger-entries?paymentId={paymentId}");
        var collection = Assert.Single(entries!, entry => entry.EntryRef == $"PAYMENT:{paymentId}");
        var reversal = Assert.Single(entries!, entry => entry.EntryRef == $"REFUND:{refundId}");
        Assert.Equal(2, entries!.Length);
        Assert.Equal(37881m, collection.Amount);
        Assert.Equal(10000m, reversal.Amount);
        Assert.NotEqual(collection.DebitAccount, collection.CreditAccount);
        Assert.Equal(collection.DebitAccount, reversal.CreditAccount);
        Assert.Equal(collection.CreditAccount, reversal.DebitAccount);

        var refundEntries = await client.GetFromJsonAsync<LedgerEntryResponse[]>($"/refund-ledger-entries?refundId={refundId}");
        Assert.Equal(reversal, Assert.Single(refundEntries!));
        using var matching = await client.PostAsJsonAsync("/payment-ledger-entries", collectionRequest);
        Assert.Equal(HttpStatusCode.OK, matching.StatusCode);
        Assert.Equal(collection.Id, (await matching.Content.ReadFromJsonAsync<CreatePaymentLedgerEntryResponse>())!.Id);
        using var changedAmount = await client.PostAsJsonAsync("/payment-ledger-entries", collectionRequest with { amount = 1m });
        Assert.Equal(HttpStatusCode.Conflict, changedAmount.StatusCode);
    }

    [Fact]
    public async Task SePayIpn_PostsOnlyAfterTheAmountsMatchAndAcceptsReplay()
    {
        using var factory = new PaymentApiFactory(enableSePay: true);
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();
        var paymentId = await CreatePaymentAsync(client, "BANK_TRANSFER");
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var invoice = await db.Payments.Where(payment => payment.Id == paymentId)
            .Select(payment => payment.InvoiceNumber).SingleAsync();
        client.DefaultRequestHeaders.Add("X-Secret-Key", PaymentApiFactory.IpnSecret);

        var ipn = new
        {
            notification_type = "ORDER_PAID",
            order = new
            {
                order_invoice_number = invoice, order_status = "CAPTURED", order_currency = "VND", order_amount = 37881m
            },
            transaction = new
            {
                transaction_id = "sepay-payment-receipt", transaction_status = "APPROVED", transaction_type = "PAYMENT",
                transaction_currency = "VND", transaction_amount = 37880m, payment_method = "BANK_TRANSFER"
            }
        };

        using var mismatch = await client.PostAsJsonAsync("/payment-notifications/sepay", ipn);
        Assert.Equal(HttpStatusCode.BadRequest, mismatch.StatusCode);
        Assert.False(await db.LedgerEntries.AnyAsync());
        Assert.False(await db.Outbox.AnyAsync());

        var matched = ipn with { transaction = ipn.transaction with { transaction_amount = 37881m } };
        using var accepted = await client.PostAsJsonAsync("/payment-notifications/sepay", matched);
        using var replay = await client.PostAsJsonAsync("/payment-notifications/sepay", matched);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        var entry = await db.LedgerEntries.SingleAsync();
        Assert.Equal(paymentId, entry.PaymentId);
        Assert.Equal(37881m, entry.Amount);
        Assert.Equal("SEPAY_CLEARING", entry.DebitAccount);
        var paymentSettled = await db.Outbox.SingleAsync();
        Assert.Equal("payment.settled", paymentSettled.Name);
        Assert.Null(paymentSettled.PublishedAt);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LedgerInsertFailure_RollsBackSettlementAndAllowsRetry(bool isRefund)
    {
        using var factory = new PaymentApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();
        var paymentId = await CreatePaymentAsync(client);
        var cashPath = $"/payments/{paymentId}/confirm-cash";
        long? refundId = null;
        if (isRefund)
        {
            using var cash = await client.PostAsync(cashPath, null);
            Assert.Equal(HttpStatusCode.OK, cash.StatusCode);
            refundId = await CreateProcessingRefundAsync(client, paymentId);
        }

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER reject_posting BEFORE INSERT ON ledger_entries
            BEGIN
                SELECT RAISE(ABORT, 'Ledger insertion failed in test');
            END;
            """);

        Task<HttpResponseMessage> ConfirmAsync() => refundId is long id
            ? client.PostAsJsonAsync($"/refunds/{id}/complete", new { providerRefundId = "refund-receipt" })
            : client.PostAsync(cashPath, null);

        using var failed = await ConfirmAsync();
        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        if (refundId is long attemptedRefundId)
        {
            var refund = await client.GetFromJsonAsync<RefundResponse>($"/refunds/{attemptedRefundId}");
            Assert.Equal("Processing", refund!.Status);
            Assert.Null(refund.ProviderRefundId);
        }
        else
        {
            var payment = await client.GetFromJsonAsync<PaymentResponse>($"/payments/{paymentId}");
            Assert.Equal("Pending", payment!.Status);
            Assert.Null(payment.ProviderTransactionId);
        }

        var entriesBeforeRetry = isRefund ? 1 : 0;
        Assert.Equal(entriesBeforeRetry, await db.LedgerEntries.CountAsync());
        Assert.Equal(entriesBeforeRetry, await db.Outbox.CountAsync());
        Assert.Equal(entriesBeforeRetry, await db.TripPaymentSyncs.CountAsync());
        await db.Database.ExecuteSqlRawAsync("DROP TRIGGER reject_posting;");
        using var recovered = await ConfirmAsync();
        Assert.Equal(HttpStatusCode.OK, recovered.StatusCode);
        Assert.Equal(entriesBeforeRetry + 1, await db.LedgerEntries.CountAsync());
        Assert.Equal(1, await db.TripPaymentSyncs.CountAsync());
    }

    private static async Task<long> CreatePaymentAsync(HttpClient client, string method = "CASH")
    {
        using var response = await client.PostAsJsonAsync("/payments",
            new { tripId = 105, paymentMethod = method, amount = 37881m });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CreatePaymentResponse>())!.Id;
    }

    private static async Task<long> CreateProcessingRefundAsync(HttpClient client, long paymentId)
    {
        using var response = await client.PostAsJsonAsync("/refunds",
            new { paymentId, amount = 10000m, idempotencyKey = "settlement-refund" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var id = (await response.Content.ReadFromJsonAsync<CreateRefundResponse>())!.Id;
        using var processed = await client.PostAsync($"/refunds/{id}/process", null);
        Assert.Equal(HttpStatusCode.OK, processed.StatusCode);
        return id;
    }
}
