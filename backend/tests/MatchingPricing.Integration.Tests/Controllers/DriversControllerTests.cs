using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MatchingPricing.Domain.Enumerators;
using MatchingPricing.Integration.Tests.Infrastructure;
using MatchingPricing.Presentation.Contracts.Requests;
using MatchingPricing.Presentation.Contracts.Responses;
using Xunit;

namespace MatchingPricing.Integration.Tests.Controllers;

public sealed class DriversControllerTests
{
    [Fact]
    public async Task GetDriverForTrip_RequiresTripAccessAndReturnsOnlyDriverIdentity()
    {
        using var tripService = new AssignedTripService();
        using var factory = new MatchingPricingApiFactory(tripService);
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        var created = await client.PostAsJsonAsync("/drivers", new CreateDriverRequest("Assigned Driver", "0909000009"));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var driver = await created.Content.ReadFromJsonAsync<DriverResponse>();
        Assert.NotNull(driver);
        tripService.DriverId = driver.Id;

        var path = $"/drivers/{driver.Id}/trips/42";
        client.DefaultRequestHeaders.Add("X-Integration-Test-Actor", "rider:12");
        var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(driver.Id, body.RootElement.GetProperty("id").GetInt64());
        Assert.Equal(driver.FullName, body.RootElement.GetProperty("fullName").GetString());
        Assert.Equal(2, body.RootElement.EnumerateObject().Count());
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/drivers/{driver.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/drivers/{driver.Id + 1}/trips/42")).StatusCode);

        client.DefaultRequestHeaders.Remove("X-Integration-Test-Actor");
        client.DefaultRequestHeaders.Add("X-Integration-Test-Actor", "rider:13");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(path)).StatusCode);
    }

    [Fact]
    public async Task CreateDriver_WithValidData_Returns201Created()
    {
        using var factory = new MatchingPricingApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        var request = new CreateDriverRequest(
            "Le Van Driver",
            "0909000001",
            new DateOnly(1989, 9, 9),
            DriverStatus.offline
        );

        var response = await client.PostAsJsonAsync("/drivers", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<DriverResponse>();
        Assert.NotNull(result);
        Assert.True(result.Id > 0);
        Assert.Equal("Le Van Driver", result.FullName);
        Assert.Equal("0909000001", result.PhoneNumber);
        Assert.Equal("offline", result.Status);
    }

    [Fact]
    public async Task CreateDriver_WithDuplicatePhone_Returns409Conflict()
    {
        using var factory = new MatchingPricingApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        var request1 = new CreateDriverRequest("D1", "0909000002");
        await client.PostAsJsonAsync("/drivers", request1);

        var request2 = new CreateDriverRequest("D2", "0909000002");
        var response = await client.PostAsJsonAsync("/drivers", request2);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task UpdateLocationAndStatus_ThenFindNearby_ReturnsDriver()
    {
        using var factory = new MatchingPricingApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        // 1. Create driver
        var createResponse = await client.PostAsJsonAsync("/drivers",
            new CreateDriverRequest("Online Driver", "0909000003"));
        var driver = await createResponse.Content.ReadFromJsonAsync<DriverResponse>();

        // 2. Go online (available)
        var statusResponse = await client.PostAsJsonAsync($"/drivers/{driver!.Id}/status",
            new UpdateDriverStatusRequest(DriverStatus.available));
        Assert.Equal(HttpStatusCode.OK, statusResponse.StatusCode);

        // 3. Update location
        var locationResponse = await client.PostAsJsonAsync($"/drivers/{driver.Id}/location",
            new UpdateDriverLocationRequest(10.7725m, 106.6980m));
        Assert.Equal(HttpStatusCode.OK, locationResponse.StatusCode);

        // 4. Query nearby
        var nearbyResponse = await client.GetAsync("/drivers?pickupLatitude=10.7730&pickupLongitude=106.6990&radiusKm=5");
        Assert.Equal(HttpStatusCode.OK, nearbyResponse.StatusCode);

        var nearbyList = await nearbyResponse.Content.ReadFromJsonAsync<IReadOnlyList<NearbyDriverResponse>>();
        Assert.NotNull(nearbyList);
        Assert.Single(nearbyList);
        Assert.Equal(driver.Id, nearbyList[0].Driver.Id);
    }

    [Fact]
    public async Task CreateDriver_WithInvalidData_Returns400BadRequest()
    {
        using var factory = new MatchingPricingApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        var request = new CreateDriverRequest("", "invalid-phone");
        var response = await client.PostAsJsonAsync("/drivers", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetDriverById_WithNonExistentId_Returns404NotFound()
    {
        using var factory = new MatchingPricingApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        var response = await client.GetAsync("/drivers/99999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private sealed class AssignedTripService : HttpMessageHandler
    {
        public long DriverId { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal("/trips/42", request.RequestUri!.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { riderId = 12L, driverId = DriverId })
            });
        }
    }
}

