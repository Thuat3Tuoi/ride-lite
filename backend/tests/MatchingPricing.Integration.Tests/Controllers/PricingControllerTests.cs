using MatchingPricing.Application.Abstractions.Pricing;
using MatchingPricing.Application.Features.Pricing;
using MatchingPricing.Infrastructure.Data.DataContext;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;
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

        async Task CheckQuoteAsync(string method, decimal fare)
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
        await CheckQuoteAsync("Regular", 37881m);
        await AddDriverAsync(3, 10.761m, "available");
        await CheckQuoteAsync("Surge", 56821m);
        await AddDriverAsync(4, 10.762m, "available");
        await CheckQuoteAsync("Regular", 37881m);
        await AddDriverAsync(5, 10.763m, "available");
        await AddDriverAsync(6, 10.764m, "available");
        await AddDriverAsync(7, 10.765m, "available");
        await CheckQuoteAsync("Discounted", 30305m);
    }

    [Fact]
    public async Task NewStrategy_IsSelectedForEstimatesAndAcceptedForExplicitCalculations()
    {
        using var factory = new MatchingPricingApiFactory();
        using var app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IPricingStrategy, PilotPricing>()));
        using var client = app.CreateClient();
        using var scope = app.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.EnsureCreatedAsync();

        using var estimate = await client.PostAsJsonAsync("/price-estimates",
            new EstimatePriceRequest(10.76m, 106.68m, 10.78m, 106.70m));
        estimate.EnsureSuccessStatusCode();
        var quote = await estimate.Content.ReadFromJsonAsync<EstimatePriceResponse>();
        Assert.Equal("Pilot", quote!.PricingMethod);
        Assert.Equal(15000m, quote.Fare);

        var request = new CalculatePriceRequest(1000m, 3m, 100m, 5m, 0m, 0m, "Pilot");
        using var calculation = await client.PostAsJsonAsync("/price-calculations", request);
        calculation.EnsureSuccessStatusCode();
        var price = await calculation.Content.ReadFromJsonAsync<CalculatePriceResponse>();
        Assert.Equal(new CalculatePriceResponse(15000m, "Pilot"), price);

        using var unknown = await client.PostAsJsonAsync("/price-calculations", request with { PricingMethod = "Missing" });
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
    }

    private sealed class PilotPricing : IPricingStrategy
    {
        public string PricingMethod => "Pilot";
        public DriverSupplyRule GetSupplyRule(PricingOptions options) => new(0, 0, Priority: 2);
        public decimal CalculateTripFare(decimal costPerDistance, decimal distance, decimal costPerTime,
            decimal estimatedTime, decimal additionalFee, decimal taxRate) => 15000m;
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
            PricingMethod: "Regular"
        );

        var response = await client.PostAsJsonAsync("/price-calculations", request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<CalculatePriceResponse>();
        Assert.NotNull(result);
        Assert.Equal(71500m, result.Price);
        Assert.Equal("Regular", result.PricingMethod);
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
            PricingMethod: "Surge"
        );

        var response = await client.PostAsJsonAsync("/price-calculations", request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<CalculatePriceResponse>();
        Assert.NotNull(result);
        Assert.Equal(99000m, result.Price);
        Assert.Equal("Surge", result.PricingMethod);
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
            PricingMethod: "Regular"
        );

        var response = await client.PostAsJsonAsync("/price-calculations", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
