using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Payment.Application.Features.Checkout;
using Payment.Application.Features.Payment.Commands.CreatePayment;
using Payment.Infrastructure.Data.DataContext;
using Payment.Infrastructure.Services.Messaging;
using Payment.Integration.Tests.Infrastructure;
using Payment.Presentation.Contracts.Responses;
using RideLite.Messaging;
using Xunit;

namespace Payment.Integration.Tests.Controllers;

public sealed class CompensationRefundTests
{
    [Theory]
    [InlineData(10_000, true)]
    [InlineData(35_061, true)]
    [InlineData(10_000, false)]
    public async Task CompensationAccountsForExistingRefunds(int priorAmount, bool priorSettled)
    {
        const int fare = 35_061;
        const long tripId = 101;
        using var factory = new PaymentApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        long paymentId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var payment = await scope.ServiceProvider.GetRequiredService<CreatePaymentHandler>()
                .OpenTripCheckoutAsync(tripId, Guid.NewGuid(), "CASH", fare, default);
            paymentId = payment.Id;
            await scope.ServiceProvider.GetRequiredService<CheckoutSettlement>().ConfirmCashAsync(paymentId, default);
        }

        var create = await client.PostAsJsonAsync("/refunds", new { paymentId, amount = priorAmount, idempotencyKey = "prior" });
        create.EnsureSuccessStatusCode();
        var priorId = (await create.Content.ReadFromJsonAsync<CreateRefundResponse>())!.Id;
        if (priorSettled)
        {
            await SettleAsync(client, priorId);
        }

        var compensationId = Guid.NewGuid();
        var request = new CompensationRequested(compensationId, paymentId, fare);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var handler = ActivatorUtilities.CreateInstance<PaymentEventHandler>(scope.ServiceProvider);
            await using var transaction = await db.Database.BeginTransactionAsync();
            await handler.HandleAsync(OutboxMessage.Create(RideEventNames.CompensationRequested, tripId, request), default);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        await using var verify = factory.Services.CreateAsyncScope();
        var stored = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(compensationId, (await stored.Payments.SingleAsync()).CompensationId);
        if (priorAmount < fare)
        {
            var remainder = await stored.Refunds.SingleAsync(row => row.IdempotencyKey == CompensationRefund.RefundKey(compensationId));
            Assert.Equal(fare - priorAmount, remainder.Amount);
            Assert.Equal(2, await stored.Refunds.CountAsync());
            await SettleAsync(client, remainder.Id);
            if (!priorSettled)
            {
                Assert.False(await stored.Outbox.AnyAsync(row => row.Name == RideEventNames.CompensationRefundSettled));
                await SettleAsync(client, priorId);
            }
        }
        else
        {
            Assert.Equal(priorId, (await stored.Refunds.SingleAsync()).Id);
        }

        var settled = await stored.Outbox.Where(row => row.Name == RideEventNames.CompensationRefundSettled).ToListAsync();
        Assert.NotEmpty(settled);
        Assert.All(settled, row =>
        {
            var refund = row.Read<CompensationRefund>();
            Assert.Equal(compensationId, refund.CompensationId);
            Assert.Equal(paymentId, refund.PaymentId);
            Assert.Equal(fare, refund.Amount);
        });
        var postings = await stored.LedgerEntries.Where(row => row.RefundId != null).ToListAsync();
        Assert.Equal(fare, postings.Sum(row => row.Amount));
        Assert.Equal(priorAmount == fare ? 1 : 2, postings.Count);
    }

    private static async Task SettleAsync(HttpClient client, long refundId)
    {
        using var process = await client.PostAsync($"/refunds/{refundId}/process", null);
        process.EnsureSuccessStatusCode();
        using var complete = await client.PostAsJsonAsync($"/refunds/{refundId}/complete", new { providerRefundId = $"cash-{refundId}" });
        complete.EnsureSuccessStatusCode();
    }
}
