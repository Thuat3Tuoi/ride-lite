using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RideLite.Messaging;
using Trip.Domain.Entities;
using Trip.Domain.Enumerators;
using Trip.Infrastructure.Data.DataContext;
using Trip.Infrastructure.Services.Messaging;
using Trip.Integration.Tests.Infrastructure;
using Trip.Presentation.Controllers;
using TripEntity = Trip.Domain.Entities.Trip;

namespace Trip.Integration.Tests.Controllers;

public sealed class TripCompensationControllerTests
{
    [Theory]
    [InlineData(TripStatus.CANCELLED)]
    [InlineData(TripStatus.NO_DRIVER_FOUND)]
    public async Task SettledPayment_ForTripThatCannotComplete_RequestsCompensationOnce(TripStatus status)
    {
        using var factory = new TripApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var trip = await SeedTripAsync(db, status);
        var handler = ActivatorUtilities.CreateInstance<TripEventHandler>(scope.ServiceProvider);
        var payment = new PaymentSettled(411, trip.Cost!.Value);

        await handler.HandleAsync(OutboxMessage.Create(RideEventNames.PaymentSettled, trip.Id, payment), default);
        await handler.HandleAsync(OutboxMessage.Create(RideEventNames.PaymentSettled, trip.Id, payment), default);

        var stored = await db.Compensations.AsNoTracking().SingleAsync();
        var message = await db.Outbox.SingleAsync(row => row.Name == RideEventNames.CompensationRequested);
        Assert.Equal(trip.Id, message.TripId);
        Assert.Equal(new CompensationRequested(stored.Id, payment.PaymentId, payment.Amount),
            message.Read<CompensationRequested>());
        var storedTrip = await db.Trips.AsNoTracking().SingleAsync(row => row.Id == trip.Id);
        Assert.Equal(status, storedTrip.Status);
        Assert.Null(storedTrip.PaymentId);

        var path = $"/trips/{trip.Id}/compensation";
        var response = await client.GetFromJsonAsync<TripCompensationController.CompensationResponse>(path);
        Assert.NotNull(response);
        Assert.Equal(stored.Id, response.Id);
        Assert.Equal("Requested", response.Status);
        using var repeated = await client.PostAsync(path, null);
        Assert.Equal(HttpStatusCode.Accepted, repeated.StatusCode);
        Assert.Equal(stored.Id, (await repeated.Content.ReadFromJsonAsync<TripCompensationController.CompensationResponse>())!.Id);
    }

    [Fact]
    public async Task SettledPayment_WithMismatchedFare_DoesNotRequestCompensation()
    {
        using var factory = new TripApiFactory();
        await factory.InitializeDatabaseAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var trip = await SeedTripAsync(db, TripStatus.CANCELLED);
        var handler = ActivatorUtilities.CreateInstance<TripEventHandler>(scope.ServiceProvider);
        var invalid = OutboxMessage.Create(RideEventNames.PaymentSettled, trip.Id, new PaymentSettled(411, trip.Cost!.Value - 1m));

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(invalid, default));

        Assert.Empty(await db.Compensations.ToListAsync());
        Assert.False(await db.Outbox.AnyAsync(row => row.Name == RideEventNames.CompensationRequested));
    }

    private static async Task<TripEntity> SeedTripAsync(ApplicationDbContext db, TripStatus status)
    {
        var rider = Rider.Create("Test Rider", "0900000951");
        db.Riders.Add(rider);
        await db.SaveChangesAsync();

        var trip = TripEntity.Create(rider.Id, "Pickup", 10.76m, 106.68m, "Dropoff", 10.78m, 106.70m, 42000m);
        if (status == TripStatus.CANCELLED)
        {
            trip.Cancel(CancelledBy.RIDER);
        }
        else
        {
            trip.MarkNoDriverFound();
        }

        db.Trips.Add(trip);
        await db.SaveChangesAsync();
        return trip;
    }
}
