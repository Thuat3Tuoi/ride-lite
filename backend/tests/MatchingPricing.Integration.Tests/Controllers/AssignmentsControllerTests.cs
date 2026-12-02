using System.Net;
using System.Net.Http.Json;
using MatchingPricing.Application.Features.Assignment;
using MatchingPricing.Domain.Enumerators;
using MatchingPricing.Integration.Tests.Infrastructure;
using MatchingPricing.Presentation.Contracts.Requests;
using MatchingPricing.Presentation.Contracts.Responses;
using Xunit;

namespace MatchingPricing.Integration.Tests.Controllers;

public sealed class AssignmentsControllerTests
{
    private static async Task<long> CreateAvailableDriverAsync(HttpClient client, string phone)
    {
        var response = await client.PostAsJsonAsync("/drivers",
            new CreateDriverRequest("Test Driver", phone, null, DriverStatus.available));
        var driver = await response.Content.ReadFromJsonAsync<DriverResponse>();

        await client.PostAsJsonAsync($"/drivers/{driver!.Id}/status",
            new UpdateDriverStatusRequest(DriverStatus.available));

        return driver.Id;
    }

    [Fact]
    public async Task CreateAssignment_ThenAccept_SetsStatusAcceptedAndDriverBusy()
    {
        using var factory = new MatchingPricingApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        var driverId = await CreateAvailableDriverAsync(client, "0908000001");

        // 1. Create assignment
        var createResponse = await client.PostAsJsonAsync("/assignments",
            new CreateAssignmentRequest(2001L, driverId, TimeSpan.FromMinutes(2)));
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var assignment = await createResponse.Content.ReadFromJsonAsync<DriverAssignmentResponse>();
        Assert.NotNull(assignment);
        Assert.Equal("OFFERED", assignment.Status);

        // 2. Accept assignment
        var acceptResponse = await client.PostAsJsonAsync($"/assignments/{assignment.Id}/accept",
            new AcceptAssignmentRequest(driverId));
        Assert.Equal(HttpStatusCode.OK, acceptResponse.StatusCode);

        // 3. Verify driver is now busy
        var driverResponse = await client.GetAsync($"/drivers/{driverId}");
        var driver = await driverResponse.Content.ReadFromJsonAsync<DriverResponse>();
        Assert.NotNull(driver);
        Assert.Equal("busy", driver.Status);
    }

    [Fact]
    public async Task ReleaseDriver_OffersNextTripAndIgnoresEarlierTripReplay()
    {
        using var tripService = new SearchingTripService();
        using var factory = new MatchingPricingApiFactory(tripService);
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();
        var driverId = await CreateAvailableDriverAsync(client, "0908000021");
        using var location = await client.PostAsJsonAsync($"/drivers/{driverId}/location",
            new UpdateDriverLocationRequest(10.77m, 106.69m));
        location.EnsureSuccessStatusCode();

        async Task OfferAndAcceptAsync(long tripId)
        {
            using var dispatch = await client.PostAsync($"/internal/dispatch/{tripId}", null);
            Assert.Equal(HttpStatusCode.NoContent, dispatch.StatusCode);
            var offers = await client.GetFromJsonAsync<DriverAssignmentResponse[]>($"/assignments?tripId={tripId}");
            var offer = Assert.Single(offers!);
            Assert.Equal(driverId, offer.DriverId);
            using var accept = await client.PostAsJsonAsync($"/assignments/{offer.Id}/accept",
                new AcceptAssignmentRequest(driverId));
            Assert.Equal(HttpStatusCode.OK, accept.StatusCode);
        }

        const long tripA = 4201;
        const long tripB = 4202;
        await OfferAndAcceptAsync(tripA);

        using var manualOverride = await client.PostAsJsonAsync($"/drivers/{driverId}/status",
            new UpdateDriverStatusRequest(DriverStatus.available));
        Assert.Equal(HttpStatusCode.Conflict, manualOverride.StatusCode);
        using var releaseA = await client.PostAsync($"/internal/dispatch/{tripA}/release-driver", null);
        Assert.Equal(HttpStatusCode.NoContent, releaseA.StatusCode);
        Assert.Equal("available", (await client.GetFromJsonAsync<DriverResponse>($"/drivers/{driverId}"))!.Status);

        await OfferAndAcceptAsync(tripB);
        var busyOnB = await client.GetFromJsonAsync<DriverResponse>($"/drivers/{driverId}");
        Assert.Equal("busy", busyOnB!.Status);

        using var delayed = await client.PostAsync($"/internal/dispatch/{tripA}/release-driver", null);
        Assert.Equal(HttpStatusCode.NoContent, delayed.StatusCode);
        Assert.Equal(busyOnB, await client.GetFromJsonAsync<DriverResponse>($"/drivers/{driverId}"));

        using var unauthorized = new HttpRequestMessage(HttpMethod.Post, $"/internal/dispatch/{tripB}/release-driver");
        unauthorized.Headers.Add("X-Integration-Test-Actor", $"driver:{driverId}");
        using var forbidden = await client.SendAsync(unauthorized);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        using var releaseB = await client.PostAsync($"/internal/dispatch/{tripB}/release-driver", null);
        Assert.Equal(HttpStatusCode.NoContent, releaseB.StatusCode);
        Assert.Equal("available", (await client.GetFromJsonAsync<DriverResponse>($"/drivers/{driverId}"))!.Status);
    }

    [Fact]
    public async Task CreateAssignment_ThenReject_SetsStatusRejected()
    {
        using var factory = new MatchingPricingApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        var driverId = await CreateAvailableDriverAsync(client, "0908000002");

        var createResponse = await client.PostAsJsonAsync("/assignments",
            new CreateAssignmentRequest(2002L, driverId, TimeSpan.FromMinutes(2)));
        var assignment = await createResponse.Content.ReadFromJsonAsync<DriverAssignmentResponse>();

        var rejectResponse = await client.PostAsJsonAsync($"/assignments/{assignment!.Id}/reject",
            new RejectAssignmentRequest(driverId));
        Assert.Equal(HttpStatusCode.OK, rejectResponse.StatusCode);
    }

    [Fact]
    public async Task RejectAssignment_OffersTheNextDriverOnce_ThenClosesTripBeyondRetryLimit()
    {
        using var tripService = new SearchingTripService();
        using var factory = new MatchingPricingApiFactory(tripService, maxRetries: 1);
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        var firstDriver = await CreateAvailableDriverAsync(client, "0908000011");
        var secondDriver = await CreateAvailableDriverAsync(client, "0908000012");
        var thirdDriver = await CreateAvailableDriverAsync(client, "0908000013");
        foreach (var (driverId, latitude) in new[] { (firstDriver, 10.770m), (secondDriver, 10.771m), (thirdDriver, 10.772m) })
        {
            using var location = await client.PostAsJsonAsync($"/drivers/{driverId}/location",
                new UpdateDriverLocationRequest(latitude, 106.69m));
            location.EnsureSuccessStatusCode();
        }

        const long tripId = 4001;
        using var create = await client.PostAsJsonAsync("/assignments", new CreateAssignmentRequest(tripId, firstDriver));
        create.EnsureSuccessStatusCode();
        var firstOffer = await create.Content.ReadFromJsonAsync<DriverAssignmentResponse>();
        Assert.NotNull(firstOffer);

        for (var repeat = 0; repeat < 2; repeat++)
        {
            using var reject = await client.PostAsJsonAsync($"/assignments/{firstOffer.Id}/reject",
                new RejectAssignmentRequest(firstDriver));
            reject.EnsureSuccessStatusCode();
        }

        var offers = await client.GetFromJsonAsync<DriverAssignmentResponse[]>($"/assignments?tripId={tripId}");
        Assert.NotNull(offers);
        var secondOffer = Assert.Single(offers, offer => offer.Status == "OFFERED");
        Assert.Equal(2, offers.Length);
        Assert.Equal(secondDriver, secondOffer.DriverId);

        tripService.FailNextNoDriver = true;
        using var failedReject = await client.PostAsJsonAsync($"/assignments/{secondOffer.Id}/reject",
            new RejectAssignmentRequest(secondDriver));
        Assert.Equal(HttpStatusCode.InternalServerError, failedReject.StatusCode);

        offers = await client.GetFromJsonAsync<DriverAssignmentResponse[]>($"/assignments?tripId={tripId}");
        Assert.NotNull(offers);
        Assert.Equal(secondOffer.Id, Assert.Single(offers, offer => offer.Status == "OFFERED").Id);

        using var lastReject = await client.PostAsJsonAsync($"/assignments/{secondOffer.Id}/reject",
            new RejectAssignmentRequest(secondDriver));
        lastReject.EnsureSuccessStatusCode();

        offers = await client.GetFromJsonAsync<DriverAssignmentResponse[]>($"/assignments?tripId={tripId}");
        Assert.NotNull(offers);
        Assert.Equal(2, offers.Length);
        Assert.All(offers, offer => Assert.Equal("REJECTED", offer.Status));
        Assert.Equal("NO_DRIVER_FOUND", tripService.Status);
    }

    [Fact]
    public async Task MultipleDrivers_FirstAcceptWins_SecondAcceptThrowsConflict()
    {
        using var factory = new MatchingPricingApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        var driver1Id = await CreateAvailableDriverAsync(client, "0908000003");
        var driver2Id = await CreateAvailableDriverAsync(client, "0908000004");
        const long tripId = 3001L;

        // Offer to both drivers
        var offer1 = await client.PostAsJsonAsync("/assignments",
            new CreateAssignmentRequest(tripId, driver1Id, TimeSpan.FromMinutes(2)));
        var assignment1 = await offer1.Content.ReadFromJsonAsync<DriverAssignmentResponse>();

        var offer2 = await client.PostAsJsonAsync("/assignments",
            new CreateAssignmentRequest(tripId, driver2Id, TimeSpan.FromMinutes(2)));
        var assignment2 = await offer2.Content.ReadFromJsonAsync<DriverAssignmentResponse>();

        // Driver 1 accepts
        var accept1 = await client.PostAsJsonAsync($"/assignments/{assignment1!.Id}/accept",
            new AcceptAssignmentRequest(driver1Id));
        Assert.Equal(HttpStatusCode.OK, accept1.StatusCode);

        // Driver 2 tries to accept -> Conflict (409)
        var accept2 = await client.PostAsJsonAsync($"/assignments/{assignment2!.Id}/accept",
            new AcceptAssignmentRequest(driver2Id));
        Assert.Equal(HttpStatusCode.Conflict, accept2.StatusCode);
    }

    [Fact]
    public async Task PricingEstimate_ReturnsCalculatedFare()
    {
        using var factory = new MatchingPricingApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        var response = await client.PostAsJsonAsync("/price-estimates",
            new EstimatePriceRequest(10.7725m, 106.6980m, 10.7950m, 106.7218m));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<EstimatePriceResponse>();
        Assert.NotNull(result);
        Assert.True(result.Fare >= 15000m);
        Assert.True(result.DistanceKm > 0);
        Assert.Equal("VND", result.Currency);
    }

    [Fact]
    public async Task HealthCheck_Returns200Ok()
    {
        using var factory = new MatchingPricingApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task CreateAssignment_WithInvalidData_Returns400BadRequest()
    {
        using var factory = new MatchingPricingApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        var response = await client.PostAsJsonAsync("/assignments",
            new CreateAssignmentRequest(0, 0));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private sealed class SearchingTripService : HttpMessageHandler
    {
        public string Status { get; private set; } = "SEARCHING_DRIVER";
        public bool FailNextNoDriver { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Get)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new DispatchTrip(Status, null, 10.77m, 106.69m))
                });
            }

            if (request.RequestUri!.AbsolutePath.EndsWith("/accept-driver", StringComparison.Ordinal))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
            }

            Assert.EndsWith("/no-driver", request.RequestUri.AbsolutePath);
            if (FailNextNoDriver)
            {
                FailNextNoDriver = false;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            }

            Status = "NO_DRIVER_FOUND";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}

