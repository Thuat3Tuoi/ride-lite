using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Payment.Infrastructure.Data.DataContext;
using Payment.Integration.Tests.Infrastructure;
using Payment.Presentation.Contracts.Responses;
using Xunit;

namespace Payment.Integration.Tests.Controllers;

public sealed class SettlementReceiptTests
{
    [Theory]
    [InlineData("BANK_TRANSFER")]
    [InlineData("NAPAS_BANK_TRANSFER")]
    [InlineData("CARD")]
    public async Task OperatorCanReconcileAReceiptOnceForItsInvoiceAndAmount(string method)
    {
        using var factory = new PaymentApiFactory(enableSePay: true);
        using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.EnsureCreatedAsync();
        var checkout = await client.PostAsJsonAsync("/payments", new { tripId = 100, paymentMethod = method, amount = 50000m });
        Assert.Equal(HttpStatusCode.Created, checkout.StatusCode);
        var payment = await db.Payments.AsNoTracking().SingleAsync();
        var invoice = payment.InvoiceNumber!;
        var paid = await SePayIpnControllerTests.SendAsync(client, PaymentApiFactory.IpnSecret, invoice, null, "50000", method,
            orderAmount: "50000");
        Assert.Equal(HttpStatusCode.OK, paid.StatusCode);

        var receipt = new { invoiceNumber = invoice, amount = 25000m, currency = "VND", receiptReference = "BANK-DEBIT-341" };
        async Task<string> OpenRefund(string key)
        {
            var result = await client.PostAsJsonAsync("/refunds", new { paymentId = payment.Id, receipt.amount, idempotencyKey = key });
            Assert.Equal(HttpStatusCode.Created, result.StatusCode);
            return "/refunds/" + (await result.Content.ReadFromJsonAsync<CreateRefundResponse>())!.Id;
        }

        var path = await OpenRefund("first");
        var confirm = path + "/confirm-settlement-receipt";
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(confirm, receipt)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync(path + "/process", null)).StatusCode);
        client.DefaultRequestHeaders.Add("X-Integration-Test-Actor", "rider:1");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(confirm, receipt)).StatusCode);
        client.DefaultRequestHeaders.Remove("X-Integration-Test-Actor");
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(confirm, receipt with { amount = 50000m })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(confirm, receipt with { invoiceNumber = "OTHER" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(confirm, receipt with { currency = "USD" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(confirm, receipt with { receiptReference = invoice })).StatusCode);
        var result = await client.PostAsJsonAsync(confirm, receipt);
        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        var saved = await result.Content.ReadFromJsonAsync<CompleteRefundResponse>();
        Assert.Equal("OperatorSettlementReceipt", saved!.ConfirmationSource);
        Assert.Equal("integration-operator", saved.ConfirmedBy);
        Assert.Null(saved.ProviderConfirmationStatus);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(confirm, receipt)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(confirm, receipt with { receiptReference = "OTHER" })).StatusCode);

        var second = await OpenRefund("second");
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync(second + "/process", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(second + "/confirm-settlement-receipt", receipt)).StatusCode);
        var posting = await db.LedgerEntries.AsNoTracking().SingleAsync(row => row.RefundId != null);
        Assert.Equal(receipt.amount, posting.Amount);
        Assert.Equal("TRIP_REVENUE", posting.DebitAccount);
        Assert.Equal("SEPAY_CLEARING", posting.CreditAccount);
    }
}
