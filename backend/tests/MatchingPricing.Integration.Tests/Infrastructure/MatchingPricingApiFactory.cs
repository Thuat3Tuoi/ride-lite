using System.Net;
using MatchingPricing.Application.Features.Assignment;
using MatchingPricing.Infrastructure.Data.DataContext;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MatchingPricing.Integration.Tests.Infrastructure;

public sealed class MatchingPricingApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _connection = new($"Data Source=matching-{Guid.NewGuid():N};Mode=Memory;Cache=Shared");
    private readonly HttpMessageHandler _tripService;
    private readonly DriverMatchingOptions _matchingOptions;

    public MatchingPricingApiFactory(HttpMessageHandler? tripService = null, int maxRetries = 3, int expiryPollSeconds = 3600)
    {
        _tripService = tripService ?? new MissingTripService();
        _matchingOptions = new DriverMatchingOptions
        {
            MaxRetries = maxRetries,
            OfferExpiryPollIntervalSeconds = expiryPollSeconds
        };
        _connection.Open();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Database", "Host=integration-tests");
        builder.ConfigureTestServices(services =>
        {
            ServiceIntegrationAuthentication.Register(services);
            services.RemoveAll<IDbContextOptionsConfiguration<ApplicationDbContext>>();
            services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
            services.RemoveAll<DbContextOptions>();
            services.RemoveAll<ApplicationDbContext>();

            services.AddDbContext<ApplicationDbContext>(options =>
                options.UseSqlite(_connection.ConnectionString));

            services.AddHttpClient(nameof(IDispatchTripClient))
                .ConfigurePrimaryHttpMessageHandler(() => _tripService);

            services.AddSingleton(_matchingOptions);
        });
    }

    public async Task InitializeDatabaseAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.EnsureCreatedAsync();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        _connection.Dispose();
    }

    private sealed class MissingTripService : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}

