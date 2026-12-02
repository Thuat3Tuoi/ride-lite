using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MatchingPricing.Application.Features.Assignment;
using MatchingPricing.Domain.Enumerators;
using MatchingPricing.Infrastructure.Data.DataContext;
using MatchingPricing.Integration.Tests.Infrastructure;
using MatchingPricing.Presentation.Contracts.Requests;
using MatchingPricing.Presentation.Contracts.Responses;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MatchingPricing.Integration.Tests.Controllers;

public sealed class AssignmentExpiryTests
{
    private const long TripId = 4100;

    [Fact]
    public async Task SilentDrivers_AreReplacedOnExpiry_AndWorkerRetriesClosingTrip()
    {
        using var trip = new SearchingTripService(failFirstClose: true);
        using var factory = new MatchingPricingApiFactory(trip, maxRetries: 1, expiryPollSeconds: 1);
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();
        var firstDriver = await AddDriverAsync(client, "0908100001", 10.770m);
        var secondDriver = await AddDriverAsync(client, "0908100002", 10.771m);
        await AddDriverAsync(client, "0908100003", 10.772m);

        await StartDispatchAsync(client);
        var firstOffer = Assert.Single(await GetOffersAsync(client));
        Assert.Equal(firstDriver, firstOffer.DriverId);
        await BackdateOfferAsync(factory, firstOffer.Id);

        var offers = await WaitForOffersAsync(client, current => current.Length == 2);
        Assert.Equal("EXPIRED", Assert.Single(offers, offer => offer.Id == firstOffer.Id).Status);
        var secondOffer = Assert.Single(offers, offer => offer.Status == "OFFERED");
        Assert.Equal(secondDriver, secondOffer.DriverId);

        await BackdateOfferAsync(factory, secondOffer.Id);
        offers = await WaitForOffersAsync(client, current => current.All(offer => offer.Status == "EXPIRED"));
        Assert.Equal(2, offers.Length);
        Assert.Equal("NO_DRIVER_FOUND", trip.Status);
        Assert.Equal(2, trip.CloseAttempts);
    }

    [Fact]
    public async Task LateAccept_ExpiresOfferOnce_AndSharesRetryLimitWithReject()
    {
        using var trip = new SearchingTripService();
        using var factory = new MatchingPricingApiFactory(trip, maxRetries: 1);
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();
        var firstDriver = await AddDriverAsync(client, "0908100011", 10.770m);
        var secondDriver = await AddDriverAsync(client, "0908100012", 10.771m);
        await AddDriverAsync(client, "0908100013", 10.772m);
        await StartDispatchAsync(client);
        var firstOffer = Assert.Single(await GetOffersAsync(client));
        await BackdateOfferAsync(factory, firstOffer.Id);

        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var late = await client.PostAsJsonAsync($"/assignments/{firstOffer.Id}/accept",
                new AcceptAssignmentRequest(firstDriver));
            Assert.Equal(HttpStatusCode.Conflict, late.StatusCode);
            Assert.Equal(3021, (await late.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetInt32());
        }

        await StartDispatchAsync(client);
        var offers = await GetOffersAsync(client);
        Assert.Equal(2, offers.Length);
        var secondOffer = Assert.Single(offers, offer => offer.Status == "OFFERED");
        Assert.Equal(secondDriver, secondOffer.DriverId);
        Assert.Equal("EXPIRED", Assert.Single(offers, offer => offer.Id == firstOffer.Id).Status);

        using var reject = await client.PostAsJsonAsync($"/assignments/{secondOffer.Id}/reject",
            new RejectAssignmentRequest(secondDriver));
        reject.EnsureSuccessStatusCode();
        Assert.Equal("NO_DRIVER_FOUND", trip.Status);
        Assert.Equal(2, (await GetOffersAsync(client)).Length);
    }

    [Fact]
    public async Task RestartDispatch_ClosesLegacyExpiredTripWhenNoOtherDriverIsAvailable()
    {
        using var trip = new SearchingTripService();
        using var factory = new MatchingPricingApiFactory(trip);
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();
        await AddDriverAsync(client, "0908100021", 10.770m);
        await StartDispatchAsync(client);
        var offer = Assert.Single(await GetOffersAsync(client));
        await BackdateOfferAsync(factory, offer.Id, markExpired: true);

        await StartDispatchAsync(client);
        await StartDispatchAsync(client);
        Assert.Equal("NO_DRIVER_FOUND", trip.Status);
        Assert.Equal(1, trip.CloseAttempts);
        Assert.Equal("EXPIRED", Assert.Single(await GetOffersAsync(client)).Status);
    }

    private static async Task<long> AddDriverAsync(HttpClient client, string phone, decimal latitude)
    {
        using var created = await client.PostAsJsonAsync("/drivers",
            new CreateDriverRequest("Test Driver", phone, new DateOnly(1994, 4, 4), DriverStatus.available));
        created.EnsureSuccessStatusCode();
        var driver = await created.Content.ReadFromJsonAsync<DriverResponse>();
        using var updated = await client.PostAsJsonAsync($"/drivers/{driver!.Id}/location",
            new UpdateDriverLocationRequest(latitude, 106.69m));
        updated.EnsureSuccessStatusCode();
        return driver.Id;
    }

    private static async Task StartDispatchAsync(HttpClient client)
    {
        using var response = await client.PostAsync($"/internal/dispatch/{TripId}", null);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private static async Task<DriverAssignmentResponse[]> GetOffersAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<DriverAssignmentResponse[]>($"/assignments?tripId={TripId}"))!;

    private static async Task<DriverAssignmentResponse[]> WaitForOffersAsync(
        HttpClient client, Func<DriverAssignmentResponse[], bool> predicate)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (true)
        {
            var offers = await GetOffersAsync(client);
            if (predicate(offers))
            {
                return offers;
            }

            await Task.Delay(75, timeout.Token);
        }
    }

    private static async Task BackdateOfferAsync(MatchingPricingApiFactory factory, long offerId, bool markExpired = false)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var offer = await db.DriverAssignments.SingleAsync(row => row.Id == offerId);
        var expiredAt = DateTimeOffset.UtcNow.AddSeconds(-1);
        db.Entry(offer).Property(row => row.OfferedAt).CurrentValue = expiredAt.AddSeconds(-30);
        db.Entry(offer).Property(row => row.ExpiresAt).CurrentValue = expiredAt;
        if (markExpired)
        {
            offer.Expire();
        }

        await db.SaveChangesAsync();
    }

    private sealed class SearchingTripService(bool failFirstClose = false) : HttpMessageHandler
    {
        private int _closeAttempts;
        public int CloseAttempts => Volatile.Read(ref _closeAttempts);
        public string Status { get; private set; } = "SEARCHING_DRIVER";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Get)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new DispatchTrip(Status, null, 10.77m, 106.69m))
                });
            }

            Assert.EndsWith("/no-driver", request.RequestUri!.AbsolutePath);
            if (Interlocked.Increment(ref _closeAttempts) == 1 && failFirstClose)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            }

            Status = "NO_DRIVER_FOUND";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}
