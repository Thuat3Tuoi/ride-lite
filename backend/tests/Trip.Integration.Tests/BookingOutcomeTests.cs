using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RideLite.Messaging;
using Trip.Domain.Entities;
using Trip.Domain.Enumerators;
using Trip.Infrastructure.Data.DataContext;
using Trip.Integration.Tests.Infrastructure;
using TripEntity = Trip.Domain.Entities.Trip;

namespace Trip.Integration.Tests;

public sealed class BookingOutcomeTests
{
    [Fact]
    public async Task RecordsOnlyCommittedDispatchResults()
    {
        using var factory = new TripApiFactory();
        await factory.InitializeDatabaseAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var rider = Rider.Create("Test Rider", "0917000011");
        db.Riders.Add(rider);
        await db.SaveChangesAsync();

        var outcomes = new List<string>();
        var listening = new AsyncLocal<bool>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            if (instrument.Meter.Name == RideLiteTelemetry.SourceName && instrument.Name == "ridelite.booking.outcomes")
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

        TripEntity RequestTrip() => TripEntity.Create(rider.Id, "Start", 10.77m, 106.69m, "End", 10.79m, 106.72m,
            42000m, autoConfirmQuote: false, pricingMethod: "Regular");

        var rejectedQuote = RequestTrip();
        var assigned = RequestTrip();
        var noDriver = RequestTrip();
        var cancelled = RequestTrip();
        db.Trips.AddRange(rejectedQuote, assigned, noDriver, cancelled);
        await db.SaveChangesAsync();
        rejectedQuote.RejectQuote();
        assigned.ConfirmQuote();
        noDriver.ConfirmQuote();
        cancelled.ConfirmQuote();
        await db.SaveChangesAsync();
        Assert.Empty(outcomes);

        var assignedId = assigned.Id;
        await using (var rolledBack = await db.Database.BeginTransactionAsync())
        {
            assigned.AcceptDriver(11);
            await db.SaveChangesAsync();
            Assert.Empty(outcomes);
            await rolledBack.RollbackAsync();
        }

        db.ChangeTracker.Clear();
        assigned = await db.Trips.SingleAsync(trip => trip.Id == assignedId);
        noDriver = await db.Trips.SingleAsync(trip => trip.Id == noDriver.Id);
        cancelled = await db.Trips.SingleAsync(trip => trip.Id == cancelled.Id);
        await using (var committed = await db.Database.BeginTransactionAsync())
        {
            assigned.AcceptDriver(12);
            await db.SaveChangesAsync();
            Assert.Empty(outcomes);
            await committed.CommitAsync();
        }

        Assert.Equal(new[] { "matched" }, outcomes);
        assigned.Cancel(CancelledBy.RIDER);
        noDriver.MarkNoDriverFound();
        cancelled.Cancel(CancelledBy.RIDER);
        db.SaveChanges();
        await db.SaveChangesAsync();
        Assert.Equal(new[] { "cancelled", "matched", "no_driver" }, outcomes.Order().ToArray());
    }
}
