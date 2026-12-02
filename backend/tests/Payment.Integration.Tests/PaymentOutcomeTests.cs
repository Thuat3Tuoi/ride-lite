using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Payment.Application.Abstractions.Data;
using Payment.Application.Features.Checkout;
using Payment.Application.Features.Payment.Commands.CreatePayment;
using Payment.Infrastructure.Data.DataContext;
using Payment.Infrastructure.Services.Messaging;
using Payment.Integration.Tests.Infrastructure;
using RideLite.Messaging;

namespace Payment.Integration.Tests;

public sealed class PaymentOutcomeTests
{
    [Fact]
    public async Task CountsCashSettlementAndCheckoutRejectionOnlyWhenCommitted()
    {
        using var factory = new PaymentApiFactory();
        await factory.InitializeDatabaseAsync();
        var outcomes = new List<string>();
        var listening = new AsyncLocal<bool>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            if (instrument.Meter.Name == RideLiteTelemetry.SourceName && instrument.Name == "ridelite.payment.outcomes")
            {
                meterListener.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((_, value, tags, _) =>
        {
            if (listening.Value && value == 1)
            {
                outcomes.Add((string)tags[0].Value!);
            }
        });
        listener.Start();
        listening.Value = true;

        var request = OutboxMessage.Create(RideEventNames.TripPaymentRequested, 100, new TripPaymentRequested("CASH", 0));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var db = services.GetRequiredService<ApplicationDbContext>();
            var open = services.GetRequiredService<CreatePaymentHandler>();
            var handler = new PaymentEventHandler(db, services.GetRequiredService<IRefundRepository>(), open);

            await using (var rolledBack = await db.Database.BeginTransactionAsync())
            {
                await handler.HandleAsync(request, default);
                await db.SaveChangesAsync();
                Assert.Empty(outcomes);
                await rolledBack.RollbackAsync();
            }

            db.ChangeTracker.Clear();
            await using (var committed = await db.Database.BeginTransactionAsync())
            {
                await handler.HandleAsync(request, default);
                await db.SaveChangesAsync();
                await db.SaveChangesAsync();
                Assert.Empty(outcomes);
                await committed.CommitAsync();
            }

            Assert.Equal(new[] { "checkout_rejected" }, outcomes);
            var paid = await open.OpenTripCheckoutAsync(101, Guid.NewGuid(), "CASH", 60000m, default);
            Assert.Equal(new[] { "checkout_rejected" }, outcomes);

            var settlement = services.GetRequiredService<CheckoutSettlement>();
            await settlement.ConfirmCashAsync(paid.Id, default);
            await settlement.ConfirmCashAsync(paid.Id, default);
            Assert.Equal(new[] { "checkout_rejected", "succeeded" }, outcomes);
            Assert.Single(await db.LedgerEntries.ToListAsync());
        }
    }
}
