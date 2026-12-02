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
                .ConfigurePrimaryHttpMessageHandler(() => new ServiceStub());
            services.AddHttpClient(nameof(ITripPaymentClient))
                .ConfigurePrimaryHttpMessageHandler(() => new ServiceStub());

            services.RemoveAll<IDbContextOptionsConfiguration<ApplicationDbContext>>();
            services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
            services.RemoveAll<DbContextOptions>();
            services.RemoveAll<ApplicationDbContext>();

            services.AddDbContext<ApplicationDbContext>(options =>
                options.UseSqlite(_connection.ConnectionString).ReplaceService<IModelCustomizer, SqliteTripModelCustomizer>());
        });
    }

    private sealed class ServiceStub : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            switch (request.RequestUri!.AbsolutePath)
            {
                case "/price-estimates":
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = JsonContent.Create(new { fare = 42000.5m, currency = "VND" })
                    };
                case "/payment-methods" when request.Method == HttpMethod.Get:
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = JsonContent.Create(new[] { new { code = "CASH" }, new { code = "BANK_TRANSFER" } })
                    };
                case "/payments":
                    var checkout = await request.Content!.ReadFromJsonAsync<Checkout>(cancellationToken);
                    return new HttpResponseMessage(HttpStatusCode.Created)
                    {
                        Content = JsonContent.Create(new
                        {
                            id = 123L, checkout!.TripId, checkout.PaymentMethod, checkout.Amount, status = "Pending"
                        })
                    };
                default:
                    return new HttpResponseMessage(request.RequestUri.AbsolutePath.StartsWith("/internal/dispatch/")
                        ? HttpStatusCode.NoContent
                        : HttpStatusCode.NotFound);
            }
        }

        private sealed record Checkout(long TripId, string PaymentMethod, decimal Amount);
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

