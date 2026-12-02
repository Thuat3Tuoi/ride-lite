using System.Net;
using System.Net.Http.Json;
using MatchingPricing.Domain.Enumerators;
using MatchingPricing.Integration.Tests.Infrastructure;
using MatchingPricing.Presentation.Contracts.Requests;
using MatchingPricing.Presentation.Contracts.Responses;
using Xunit;

namespace MatchingPricing.Integration.Tests.Controllers;

public sealed class PricingControllerTests
{
    [Fact]
    public async Task EstimatePrice_WithValidCoordinates_Returns200Ok()
    {
        using var factory = new MatchingPricingApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        var request = new EstimatePriceRequest(10.7725m, 106.6980m, 10.7900m, 106.7200m);
        var response = await client.PostAsJsonAsync("/price-estimates", request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<EstimatePriceResponse>();
        Assert.NotNull(result);
        Assert.True(result.Fare > 0);
        Assert.True(result.DistanceKm > 0);
        Assert.Equal("VND", result.Currency);
    }

    [Fact]
    public async Task EstimatePrice_UsesFreshNearbySupplyToSelectStrategy()
    {
        using var factory = new MatchingPricingApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        async Task AddDriverAsync(int number, decimal latitude, string status)
        {
            using var created = await client.PostAsJsonAsync("/drivers",
                new { fullName = $"Driver {number}", phoneNumber = $"090000001{number}", status });
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            var driver = (await created.Content.ReadFromJsonAsync<DriverResponse>())!;
            using var location = await client.PostAsJsonAsync($"/drivers/{driver.Id}/location",
                new { latitude, longitude = 106.68m });
            Assert.Equal(HttpStatusCode.OK, location.StatusCode);
        }

        async Task CheckQuoteAsync(PricingMethod method, decimal fare)
        {
            using var response = await client.PostAsJsonAsync("/price-estimates",
                new EstimatePriceRequest(10.76m, 106.68m, 10.78m, 106.70m));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var quote = (await response.Content.ReadFromJsonAsync<EstimatePriceResponse>())!;
            Assert.Equal(method, quote.PricingMethod);
            Assert.Equal(fare, quote.Fare);
        }

        await AddDriverAsync(1, 11m, "available");
        await AddDriverAsync(2, 10.76m, "offline");
        await CheckQuoteAsync(PricingMethod.Regular, 37881m);
        await AddDriverAsync(3, 10.761m, "available");
        await CheckQuoteAsync(PricingMethod.Surge, 56821m);
        await AddDriverAsync(4, 10.762m, "available");
        await CheckQuoteAsync(PricingMethod.Regular, 37881m);
        await AddDriverAsync(5, 10.763m, "available");
        await AddDriverAsync(6, 10.764m, "available");
        await AddDriverAsync(7, 10.765m, "available");
        await CheckQuoteAsync(PricingMethod.Discounted, 30305m);
    }

    [Fact]
    public async Task EstimatePrice_WithInvalidCoordinates_Returns400BadRequest()
    {
        using var factory = new MatchingPricingApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        var request = new EstimatePriceRequest(999m, 106.6980m, 10.7900m, 106.7200m);
        var response = await client.PostAsJsonAsync("/price-estimates", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task CalculatePrice_WithRegularMethod_Returns200Ok()
    {
        using var factory = new MatchingPricingApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        var request = new CalculatePriceRequest(
            CostPerDistance: 10000m,
            Distance: 5m,
            CostPerTime: 1000m,
            EstimatedTime: 10m,
            AdditionalFee: 5000m,
            TaxRate: 0.10m,
            PricingMethod: Domain.Enumerators.PricingMethod.Regular
        );

        var response = await client.PostAsJsonAsync("/price-calculations", request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<CalculatePriceResponse>();
        Assert.NotNull(result);
        Assert.Equal(71500m, result.Price);
        Assert.Equal(Domain.Enumerators.PricingMethod.Regular, result.PricingMethod);
    }

    [Fact]
    public async Task CalculatePrice_WithSurgeMethod_Returns200Ok()
    {
        using var factory = new MatchingPricingApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        var request = new CalculatePriceRequest(
            CostPerDistance: 10000m,
            Distance: 5m,
            CostPerTime: 1000m,
            EstimatedTime: 10m,
            AdditionalFee: 0m,
            TaxRate: 0.10m,
            PricingMethod: Domain.Enumerators.PricingMethod.Surge
        );

        var response = await client.PostAsJsonAsync("/price-calculations", request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<CalculatePriceResponse>();
        Assert.NotNull(result);
        Assert.Equal(99000m, result.Price);
        Assert.Equal(Domain.Enumerators.PricingMethod.Surge, result.PricingMethod);
    }

    [Fact]
    public async Task CalculatePrice_WithNegativeDistance_Returns400BadRequest()
    {
        using var factory = new MatchingPricingApiFactory();
        using var client = factory.CreateClient();
        await factory.InitializeDatabaseAsync();

        var request = new CalculatePriceRequest(
            CostPerDistance: 10000m,
            Distance: -5m,
            CostPerTime: 1000m,
            EstimatedTime: 10m,
            AdditionalFee: 0m,
            TaxRate: 0.10m,
            PricingMethod: Domain.Enumerators.PricingMethod.Regular
        );

        var response = await client.PostAsJsonAsync("/price-calculations", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
