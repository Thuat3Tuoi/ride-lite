using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Net;
using System.Net.Http.Json;
using Trip.Application.Abstractions.Payment;
using Trip.Infrastructure.Data.DataContext;
using Trip.Infrastructure.Services.Pricing;
using TripEntity = Trip.Domain.Entities.Trip;

namespace Trip.Integration.Tests.Infrastructure;

public sealed class TripApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _connection = new($"Data Source=trip-{Guid.NewGuid():N};Mode=Memory;Cache=Shared");
    private int _dispatchRequests;

    public Func<CancellationToken, Task<HttpResponseMessage>>? OnPricingRequest { get; set; }
    public Func<HttpResponseMessage>? OnDispatchRequest { get; set; }
    public int DispatchRequests => Volatile.Read(ref _dispatchRequests);

    public TripApiFactory()
    {
        _connection.Open();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Database", "Host=integration-tests");
        builder.ConfigureTestServices(services =>
        {
            ServiceIntegrationAuthentication.Register(services);
            services.AddHttpClient(nameof(MatchingPricingClient))
                .ConfigurePrimaryHttpMessageHandler(() => new ServiceStub(this));
            services.AddHttpClient(nameof(ITripPaymentClient))
                .ConfigurePrimaryHttpMessageHandler(() => new ServiceStub(this));

            services.RemoveAll<IDbContextOptionsConfiguration<ApplicationDbContext>>();
            services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
            services.RemoveAll<DbContextOptions>();
            services.RemoveAll<ApplicationDbContext>();

            services.AddDbContext<ApplicationDbContext>(options =>
                options.UseSqlite(_connection.ConnectionString).ReplaceService<IModelCustomizer, SqliteTripModelCustomizer>());
        });
    }

    private sealed class ServiceStub(TripApiFactory factory) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path == "/price-estimates" && factory.OnPricingRequest is { } price)
            {
                return price(cancellationToken);
            }

            if (path.StartsWith("/internal/dispatch/") && request.Method == HttpMethod.Post
                && !path.EndsWith("/release-driver"))
            {
                Interlocked.Increment(ref factory._dispatchRequests);
                if (factory.OnDispatchRequest is { } dispatch)
                {
                    return Task.FromResult(dispatch());
                }
            }

            var response = path switch
            {
                "/price-estimates" => new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new { fare = 42000.5m, currency = "VND" })
                },
                "/payment-methods" when request.Method == HttpMethod.Get => new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new[] { new { code = "CASH" }, new { code = "BANK_TRANSFER" } })
                },
                "/payments" => throw new InvalidOperationException("Checkout creation must use the outbox."),
                _ => new HttpResponseMessage(path.StartsWith("/internal/dispatch/")
                    ? HttpStatusCode.NoContent
                    : HttpStatusCode.NotFound)
            };
            return Task.FromResult(response);
        }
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

    private sealed class SqliteTripModelCustomizer(ModelCustomizerDependencies dependencies) : ModelCustomizer(dependencies)
    {
        public override void Customize(ModelBuilder modelBuilder, DbContext context)
        {
            base.Customize(modelBuilder, context);

            // The trip repository orders by CreatedAt, which SQLite cannot sort as DateTimeOffset.
            modelBuilder.Entity<TripEntity>().Property(trip => trip.CreatedAt)
                .HasConversion(value => value.UtcTicks, value => new DateTimeOffset(value, TimeSpan.Zero));
        }
    }
}

