using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RideLite.Messaging;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Trip.Application.Features.Trip.Commands.RetryTripQuote;
using Trip.Domain.Enumerators;
using Trip.Integration.Tests.Infrastructure;
using Trip.Infrastructure.Data.DataContext;
using Trip.Infrastructure.Services.Messaging;
using Trip.Presentation.Contracts.Requests;
using Trip.Presentation.Contracts.Responses;
using Xunit;

namespace Trip.Integration.Tests.Controllers;

public sealed class TripsControllerTests
{
    private static async Task<long> CreateRiderAsync(HttpClient client, string phone)
    {
        var response = await client.PostAsJsonAsync("/riders", new CreateRiderRequest(
            "Test Rider",
            phone,
            new DateOnly(1993, 3, 3)
        ));
        var rider = await response.Content.ReadFromJsonAsync<RiderResponse>();
        return rider!.Id;
    }

    [Fact]
    public async Task CreateTrip_WithValidData_Returns201CreatedAndCalculatesFare()
    {
        using var factory = new TripApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        var riderId = await CreateRiderAsync(client, "0922000001");
        var request = new CreateTripRequest(
            RiderId: riderId,
            PickupAddress: "Ben Thanh, District 1, HCMC",
            PickupLatitude: 10.7725m,
            PickupLongitude: 106.6980m,
            DropoffAddress: "Landmark 81, Binh Thanh, HCMC",
            DropoffLatitude: 10.7950m,
            DropoffLongitude: 106.7218m,
            ClientFare: 1000m // Client offers very low fare
        );

        var response = await client.PostAsJsonAsync("/trips", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<TripResponse>();
        Assert.NotNull(result);
        Assert.True(result.Id > 0);
        Assert.Equal(riderId, result.RiderId);
        Assert.Equal("REQUESTED", result.Status);
        // Persisted price MUST be authoritative from PricingService, not 1000m!
        Assert.Equal(42001m, result.Cost);
        Assert.Equal("Regular", result.PricingMethod);
    }

    [Fact]
    public async Task CreateTrip_PreservesAndConfirmsANewPricingMethod()
    {
        using var factory = new TripApiFactory();
        factory.OnPricingRequest = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new { fare = 15000m, currency = "VND", pricingMethod = "Pilot" })
        });
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();
        var riderId = await CreateRiderAsync(client, "0922000001");
        var request = new CreateTripRequest(riderId, "Start", 10.77m, 106.69m, "End", 10.79m, 106.72m,
            AutoConfirmQuote: true, ExpectedFare: 15000m, ExpectedPricingMethod: "Pilot");

        using var created = await client.PostAsJsonAsync("/trips", request);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var saved = await client.GetFromJsonAsync<TripResponse>(created.Headers.Location);
        Assert.Equal("Pilot", saved!.PricingMethod);
        Assert.Equal(15000m, saved.Cost);
        Assert.Equal("SEARCHING_DRIVER", saved.Status);
        Assert.Equal(1, factory.DispatchRequests);
    }

    [Fact]
    public async Task CreateTrip_RejectsChangedQuoteAndKeepsConfirmedFare()
    {
        using var factory = new TripApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();
        var riderId = await CreateRiderAsync(client, "0922000099");
        var request = new CreateTripRequest(riderId, "Start", 10.77m, 106.69m, "End", 10.79m, 106.72m,
            AutoConfirmQuote: true, ExpectedFare: 42001m, ExpectedPricingMethod: "Surge");

        using var stale = await client.PostAsJsonAsync("/trips", request);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var conflict = await stale.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1015, conflict.GetProperty("code").GetInt32());
        var tripId = conflict.GetProperty("tripId").GetInt64();
        var revised = await client.GetFromJsonAsync<TripResponse>(stale.Headers.Location);
        Assert.Equal(tripId, revised!.Id);
        Assert.Equal("REQUESTED", revised.Status);
        Assert.Equal("Regular", revised.PricingMethod);
        Assert.False(revised.QuotePending);
        Assert.Equal(0, factory.DispatchRequests);

        using var incomplete = await client.PostAsJsonAsync("/trips", request with { ExpectedPricingMethod = null });
        Assert.Equal(HttpStatusCode.BadRequest, incomplete.StatusCode);

        using var confirmed = await client.PostAsync($"/trips/{tripId}/confirm-quote", null);
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        var saved = await client.GetFromJsonAsync<TripResponse>($"/trips/{tripId}");
        Assert.Equal(42001m, saved!.Cost);
        Assert.Equal("Regular", saved.PricingMethod);
    }

    [Fact]
    public async Task CreateTrip_WhenPricingIsUnavailable_SavesRequestBeforePricingAndAllowsRetryOnSameTrip()
    {
        using var factory = new TripApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();
        var riderId = await CreateRiderAsync(client, "0922000098");
        long savedTripId = 0;
        var pricingAttempts = 0;
        factory.OnPricingRequest = async cancellationToken =>
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var row = await db.Trips.SingleAsync(trip => trip.RiderId == riderId, cancellationToken);
            Assert.Equal(TripStatus.REQUESTED, row.Status);
            Assert.Null(row.Cost);
            savedTripId = row.Id;
            pricingAttempts++;
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        };

        client.DefaultRequestHeaders.Add("X-Integration-Test-Actor", $"rider:{riderId}");
        var request = new CreateTripRequest(riderId, "Start", 10.77m, 106.69m, "End", 10.79m, 106.72m,
            ClientFare: 1m, AutoConfirmQuote: true, ExpectedFare: 42001m, ExpectedPricingMethod: "Regular");
        using var created = await client.PostAsJsonAsync("/trips", request);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var trip = await created.Content.ReadFromJsonAsync<TripResponse>();
        Assert.Equal(3, pricingAttempts);
        Assert.Equal(savedTripId, trip!.Id);
        Assert.True(trip.QuotePending);
        Assert.Null(trip.Cost);
        Assert.Null(trip.PricingMethod);
        var location = created.Headers.Location!;
        Assert.True((await client.GetFromJsonAsync<TripResponse>(location))!.QuotePending);

        using var tooSoon = await client.PostAsync($"{location}/confirm-quote", null);
        Assert.Equal(HttpStatusCode.Conflict, tooSoon.StatusCode);
        Assert.Equal(1018, (await tooSoon.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetInt32());

        var retryPath = $"{location}/retry-quote";
        using var otherRider = factory.CreateClient();
        otherRider.DefaultRequestHeaders.Add("X-Integration-Test-Actor", $"rider:{riderId + 1}");
        using var forbidden = await otherRider.PostAsync(retryPath, null);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        using var stillUnavailable = await client.PostAsync(retryPath, null);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, stillUnavailable.StatusCode);
        Assert.Equal(1008, (await stillUnavailable.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetInt32());
        Assert.Equal(0, factory.DispatchRequests);

        factory.OnPricingRequest = null;
        using var recovered = await client.PostAsync(retryPath, null);
        Assert.Equal(HttpStatusCode.OK, recovered.StatusCode);
        var quote = await recovered.Content.ReadFromJsonAsync<RetryTripQuoteResult>();
        Assert.Equal(trip.Id, quote!.Id);
        Assert.Equal(42001m, quote.Cost);
        Assert.Equal("Regular", quote.PricingMethod);
        Assert.Equal("REQUESTED", quote.Status);
        Assert.False((await client.GetFromJsonAsync<TripResponse>(location))!.QuotePending);

        factory.OnPricingRequest = _ => throw new InvalidOperationException("A saved quote must be reused.");
        using var repeated = await client.PostAsync(retryPath, null);
        Assert.Equal(quote, await repeated.Content.ReadFromJsonAsync<RetryTripQuoteResult>());
        Assert.Equal(0, factory.DispatchRequests);

        using var confirmed = await client.PostAsync($"{location}/confirm-quote", null);
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        var saved = await client.GetFromJsonAsync<TripResponse>(location);
        Assert.Equal("SEARCHING_DRIVER", saved!.Status);
        Assert.Equal(quote.Cost, saved.Cost);
        Assert.Equal(1, factory.DispatchRequests);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PermanentMatchingRejection_StopsAfterOneRequestAndClosesSavedTrip(bool duringDispatch)
    {
        using var factory = new TripApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();
        var riderId = await CreateRiderAsync(client, "0922000001");
        var quoteCalls = 0;
        factory.OnPricingRequest = _ =>
        {
            quoteCalls++;
            var response = duringDispatch
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { fare = 9000, currency = "VND" }) }
                : new HttpResponseMessage(HttpStatusCode.BadRequest);
            return Task.FromResult(response);
        };
        factory.OnDispatchRequest = () => new HttpResponseMessage(HttpStatusCode.BadRequest);
        var request = new CreateTripRequest(riderId, "Start", 10.77m, 106.69m, "End", 10.79m, 106.72m,
            AutoConfirmQuote: true);

        using var response = await client.PostAsJsonAsync("/trips", request);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1019, error.GetProperty("code").GetInt32());
        var path = $"/trips/{error.GetProperty("tripId").GetInt64()}";
        var trip = await client.GetFromJsonAsync<TripResponse>(path);
        Assert.Equal("CANCELLED", trip!.Status);
        Assert.Equal("SYSTEM", trip.CancelledBy);
        Assert.False(trip.QuotePending);
        using var repeated = await client.PostAsync(path + (duringDispatch ? "/confirm-quote" : "/retry-quote"), null);
        Assert.False(repeated.IsSuccessStatusCode);
        Assert.Equal(1, quoteCalls);
        Assert.Equal(duringDispatch ? 1 : 0, factory.DispatchRequests);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TransientDispatch_RetriesSameTripAtMostThreeTimes(bool recovers)
    {
        using var factory = new TripApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();
        var riderId = await CreateRiderAsync(client, "0922000001");
        factory.OnDispatchRequest = () => new HttpResponseMessage(
            recovers && factory.DispatchRequests == 2 ? HttpStatusCode.NoContent : HttpStatusCode.ServiceUnavailable);
        var request = new CreateTripRequest(riderId, "Start", 10.77m, 106.69m, "End", 10.79m, 106.72m,
            AutoConfirmQuote: true);

        using var response = await client.PostAsJsonAsync("/trips", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var trip = await response.Content.ReadFromJsonAsync<TripResponse>();
        Assert.Equal("SEARCHING_DRIVER", trip!.Status);
        Assert.Equal(!recovers, trip.DispatchPending == true);
        Assert.Equal(recovers ? 2 : 3, factory.DispatchRequests);
    }

    [Fact]
    public async Task CreateTrip_WithNonExistentRider_Returns404NotFound()
    {
        using var factory = new TripApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        var request = new CreateTripRequest(
            RiderId: 999999,
            PickupAddress: "A",
            PickupLatitude: 10.77m,
            PickupLongitude: 106.69m,
            DropoffAddress: "B",
            DropoffLatitude: 10.79m,
            DropoffLongitude: 106.72m
        );

        var response = await client.PostAsJsonAsync("/trips", request);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task TripLifecycle_FullWorkflow_Succeeds()
    {
        using var factory = new TripApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        var riderId = await CreateRiderAsync(client, "0922000002");

        // 1. Create Trip (REQUESTED)
        var createResponse = await client.PostAsJsonAsync("/trips", new CreateTripRequest(
            riderId, "Start", 10.77m, 106.69m, "End", 10.79m, 106.72m));
        var trip = await createResponse.Content.ReadFromJsonAsync<TripResponse>();
        Assert.NotNull(trip);
        Assert.Equal("REQUESTED", trip.Status);
        var tripId = trip.Id;

        // Confirm Quote -> SEARCHING_DRIVER
        var confirmResponse = await client.PostAsJsonAsync($"/trips/{tripId}/confirm-quote", new { });
        Assert.Equal(HttpStatusCode.OK, confirmResponse.StatusCode);

        // 2. Accept Driver -> DRIVER_ACCEPTED
        var acceptResponse = await client.PostAsJsonAsync($"/trips/{tripId}/accept-driver",
            new AcceptTripDriverRequest(555L));
        Assert.Equal(HttpStatusCode.OK, acceptResponse.StatusCode);

        // 3. Driver Arrived -> DRIVER_ARRIVED
        var arrivedResponse = await client.PostAsJsonAsync($"/trips/{tripId}/driver-arrived", new { });
        Assert.Equal(HttpStatusCode.OK, arrivedResponse.StatusCode);

        // 4. Start Trip -> IN_PROGRESS
        var startResponse = await client.PostAsJsonAsync($"/trips/{tripId}/start", new { });
        Assert.Equal(HttpStatusCode.OK, startResponse.StatusCode);

        var prematureCompletion = await client.PostAsJsonAsync($"/trips/{tripId}/complete", new { });
        Assert.Equal(HttpStatusCode.BadRequest, prematureCompletion.StatusCode);

        var droppedOff = await client.PostAsJsonAsync($"/trips/{tripId}/dropoff", new { });
        Assert.Equal(HttpStatusCode.Accepted, droppedOff.StatusCode);
        var checkout = await droppedOff.Content.ReadFromJsonAsync<
            Trip.Application.Features.Trip.Commands.DropOffTrip.DropOffTripResult>();
        Assert.Null(checkout!.PaymentId);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.True(await db.Set<Trip.Domain.Entities.TripDriverRelease>().AnyAsync(row => row.TripId == tripId));
        }
        var unpaidCompletion = await client.PostAsJsonAsync($"/trips/{tripId}/complete", new { });
        Assert.Equal(HttpStatusCode.BadRequest, unpaidCompletion.StatusCode);

        var payment = new MarkTripPaidRequest { PaymentId = 123L };
        var confirmed = await client.PostAsJsonAsync($"/trips/{tripId}/mark-paid", payment);
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);

        var retry = await client.PostAsJsonAsync($"/trips/{tripId}/mark-paid", payment);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        var otherPayment = await client.PostAsJsonAsync($"/trips/{tripId}/mark-paid",
            new MarkTripPaidRequest { PaymentId = 124L });
        Assert.Equal(HttpStatusCode.BadRequest, otherPayment.StatusCode);

        // 6. Verify final state via GET /trips/{id}
        var getResponse = await client.GetAsync($"/trips/{tripId}");
        var finalTrip = await getResponse.Content.ReadFromJsonAsync<TripResponse>();
        Assert.NotNull(finalTrip);
        Assert.Equal("COMPLETED", finalTrip.Status);
        Assert.Equal(555L, finalTrip.DriverId);
        Assert.NotNull(finalTrip.AcceptedAt);
        Assert.NotNull(finalTrip.DriverArrivedAt);
        Assert.NotNull(finalTrip.StartedAt);
        Assert.NotNull(finalTrip.CompletedAt);
        Assert.Equal(payment.PaymentId, finalTrip.PaymentId);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var completed = await db.Outbox.SingleAsync(row =>
                row.TripId == tripId && row.Name == RideEventNames.RideCompleted);
            Assert.Equal(new DriverAssigned(555L), completed.Read<DriverAssigned>());
            Assert.True(await db.Set<Trip.Domain.Entities.TripDriverRelease>().AnyAsync(row => row.TripId == tripId));
        }

        var completeResponse = await client.PostAsJsonAsync($"/trips/{tripId}/complete", new { });
        Assert.Equal(HttpStatusCode.OK, completeResponse.StatusCode);
    }

    [Fact]
    public async Task CancelTrip_WhenSearching_Returns200Ok()
    {
        using var factory = new TripApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        var riderId = await CreateRiderAsync(client, "0922000003");
        var createResponse = await client.PostAsJsonAsync("/trips", new CreateTripRequest(
            riderId, "Start", 10.77m, 106.69m, "End", 10.79m, 106.72m));
        var trip = await createResponse.Content.ReadFromJsonAsync<TripResponse>();

        var cancelResponse = await client.PostAsJsonAsync($"/trips/{trip!.Id}/cancel",
            new CancelTripRequest(CancelledBy.RIDER, "Found another ride"));
        Assert.Equal(HttpStatusCode.OK, cancelResponse.StatusCode);

        var getResponse = await client.GetAsync($"/trips/{trip.Id}");
        var cancelledTrip = await getResponse.Content.ReadFromJsonAsync<TripResponse>();
        Assert.NotNull(cancelledTrip);
        Assert.Equal("CANCELLED", cancelledTrip.Status);
        Assert.Equal("RIDER", cancelledTrip.CancelledBy);
        Assert.Equal("Found another ride", cancelledTrip.CancelReason);
        Assert.NotNull(cancelledTrip.CancelledAt);
    }

    [Fact]
    public async Task MarkNoDriverFound_WhenSearching_Returns200Ok()
    {
        using var factory = new TripApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        var riderId = await CreateRiderAsync(client, "0922000004");
        var createResponse = await client.PostAsJsonAsync("/trips", new CreateTripRequest(
            riderId, "Start", 10.77m, 106.69m, "End", 10.79m, 106.72m, AutoConfirmQuote: true));
        var trip = await createResponse.Content.ReadFromJsonAsync<TripResponse>();

        var response = await client.PostAsJsonAsync($"/trips/{trip!.Id}/no-driver", new { });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var getResponse = await client.GetAsync($"/trips/{trip.Id}");
        var finalTrip = await getResponse.Content.ReadFromJsonAsync<TripResponse>();
        Assert.NotNull(finalTrip);
        Assert.Equal("NO_DRIVER_FOUND", finalTrip.Status);
    }

    [Fact]
    public async Task HealthCheck_Returns200Ok()
    {
        using var factory = new TripApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task PaymentLifecycle_DropOffQueuesOneRequestAndRetryUsesNewAttemptAfterRejection()
    {
        using var factory = new TripApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        var riderId = await CreateRiderAsync(client, "0922000005");
        var createResponse = await client.PostAsJsonAsync("/trips", new CreateTripRequest(
            riderId, "Start", 10.77m, 106.69m, "End", 10.79m, 106.72m, AutoConfirmQuote: true));
        var trip = await createResponse.Content.ReadFromJsonAsync<TripResponse>();

        // accept-driver -> driver-arrived -> start
        await client.PostAsJsonAsync($"/trips/{trip!.Id}/accept-driver", new AcceptTripDriverRequest(123L));
        await client.PostAsJsonAsync($"/trips/{trip.Id}/driver-arrived", new { });
        await client.PostAsJsonAsync($"/trips/{trip.Id}/start", new { });

        var unavailableMethod = await client.PostAsJsonAsync($"/trips/{trip.Id}/dropoff",
            new { paymentMethod = "CARD" });
        Assert.Equal(HttpStatusCode.BadRequest, unavailableMethod.StatusCode);
        var stillInProgress = await client.GetFromJsonAsync<TripResponse>($"/trips/{trip.Id}");
        Assert.Equal("IN_PROGRESS", stillInProgress!.Status);

        // dropoff -> PAYMENT_PENDING
        var dropoffResp = await client.PostAsJsonAsync($"/trips/{trip.Id}/dropoff",
            new { paymentMethod = "BANK_TRANSFER" });
        Assert.Equal(HttpStatusCode.Accepted, dropoffResp.StatusCode);
        Assert.Equal($"/trips/{trip.Id}/payment-retry", dropoffResp.Headers.Location!.OriginalString);
        var repeated = await client.PostAsJsonAsync($"/trips/{trip.Id}/dropoff", new { });
        Assert.Equal(HttpStatusCode.Accepted, repeated.StatusCode);

        Guid firstAttemptId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var request = await db.Outbox.SingleAsync(row => row.Name == RideEventNames.TripPaymentRequested);
            Assert.Equal(trip.Id, request.TripId);
            Assert.Equal(new TripPaymentRequested("BANK_TRANSFER", trip.Cost!.Value), request.Read<TripPaymentRequested>());
            firstAttemptId = request.Id;

            var handler = ActivatorUtilities.CreateInstance<TripEventHandler>(scope.ServiceProvider);
            var rejected = OutboxMessage.Create(RideEventNames.PaymentCheckoutRejected, trip.Id,
                new PaymentCheckoutRejected(firstAttemptId, false, "Checkout unavailable"));
            await handler.HandleAsync(rejected, default);
            await db.SaveChangesAsync();
        }

        var failed = await client.GetFromJsonAsync<TripResponse>($"/trips/{trip.Id}");
        Assert.Equal("PAYMENT_FAILED", failed!.Status);
        var retry = await client.PostAsJsonAsync($"/trips/{trip.Id}/retry-payment", new { });
        Assert.Equal(HttpStatusCode.Accepted, retry.StatusCode);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var request = await db.Outbox.SingleAsync(row =>
                row.Name == RideEventNames.TripPaymentRequested && row.Id != firstAttemptId);
            Assert.Equal(new TripPaymentRequested("BANK_TRANSFER", trip.Cost!.Value), request.Read<TripPaymentRequested>());

            var handler = ActivatorUtilities.CreateInstance<TripEventHandler>(scope.ServiceProvider);
            var stale = OutboxMessage.Create(RideEventNames.PaymentCheckoutRejected, trip.Id,
                new PaymentCheckoutRejected(firstAttemptId, false, "Previous attempt"));
            await handler.HandleAsync(stale, default);
            var opened = OutboxMessage.Create(RideEventNames.PaymentCheckoutOpened, trip.Id,
                new PaymentCheckoutOpened(request.Id, 888L, AwaitingPayment: true));
            await handler.HandleAsync(opened, default);
            await db.SaveChangesAsync();
        }

        var ready = await client.GetFromJsonAsync<System.Text.Json.JsonElement>($"/trips/{trip.Id}/payment-retry");
        Assert.Equal(888L, ready.GetProperty("paymentId").GetInt64());
        Assert.Equal("/api/payments/888/checkout", ready.GetProperty("checkoutUrl").GetString());

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var handler = ActivatorUtilities.CreateInstance<TripEventHandler>(scope.ServiceProvider);
            var settled = OutboxMessage.Create(RideEventNames.PaymentSettled, trip.Id, new PaymentSettled(888L, trip.Cost!.Value));
            await handler.HandleAsync(settled, default);
        }

        var getResponse = await client.GetAsync($"/trips/{trip.Id}");
        var finalTrip = await getResponse.Content.ReadFromJsonAsync<TripResponse>();
        Assert.NotNull(finalTrip);
        Assert.Equal("COMPLETED", finalTrip.Status);
        Assert.Equal(888L, finalTrip.PaymentId);
        Assert.NotNull(finalTrip.CompletedAt);
        using var compensation = await client.GetAsync($"/trips/{trip.Id}/compensation");
        Assert.Equal(HttpStatusCode.NotFound, compensation.StatusCode);

        foreach (var filter in new[] { $"riderId={riderId}", "driverId=123", "status=COMPLETED" })
        {
            var trips = await client.GetFromJsonAsync<TripResponse[]>($"/trips?{filter}");
            Assert.Contains(trips!, item => item.Id == trip.Id);
        }

        using var ambiguous = await client.GetAsync($"/trips?riderId={riderId}&status=COMPLETED");
        Assert.Equal(HttpStatusCode.BadRequest, ambiguous.StatusCode);
    }

    [Fact]
    public async Task QuoteConfirmation_WhenRiderRejects_Returns200AndCancelsTrip()
    {
        using var factory = new TripApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        var riderId = await CreateRiderAsync(client, "0922000006");
        var createResponse = await client.PostAsJsonAsync("/trips", new CreateTripRequest(
            riderId, "Start", 10.77m, 106.69m, "End", 10.79m, 106.72m, AutoConfirmQuote: false));
        var trip = await createResponse.Content.ReadFromJsonAsync<TripResponse>();
        Assert.NotNull(trip);
        Assert.Equal("REQUESTED", trip.Status);

        var rejectResp = await client.PostAsJsonAsync($"/trips/{trip.Id}/reject-quote",
            new RejectTripQuoteRequest { Reason = "Price is too high" });
        Assert.Equal(HttpStatusCode.OK, rejectResp.StatusCode);

        var getResponse = await client.GetAsync($"/trips/{trip.Id}");
        var finalTrip = await getResponse.Content.ReadFromJsonAsync<TripResponse>();
        Assert.NotNull(finalTrip);
        Assert.Equal("CANCELLED", finalTrip.Status);
        Assert.Equal("Price is too high", finalTrip.CancelReason);
        Assert.Equal("RIDER", finalTrip.CancelledBy);
    }

    [Fact]
    public async Task GetQuote_Returns200OkWithEstimatedFare()
    {
        using var factory = new TripApiFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/trip-quotes", new TripQuoteRequest
        {
            PickupLatitude = 10.7725m,
            PickupLongitude = 106.6980m,
            DropoffLatitude = 10.7950m,
            DropoffLongitude = 106.7218m
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<Trip.Application.Features.Trip.Queries.GetTripQuote.GetTripQuoteResult>();
        Assert.NotNull(result);
        Assert.Equal(42001m, result.EstimatedFare);
    }
}
