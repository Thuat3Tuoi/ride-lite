using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Payment.Application.Abstractions.Email;
using Payment.Application.Features.Checkout;
using Payment.Infrastructure.Data.DataContext;

namespace Payment.Integration.Tests.Infrastructure;

public sealed class PaymentApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _connection = new($"Data Source=payment-{Guid.NewGuid():N};Mode=Memory;Cache=Shared");
    private readonly bool _enableSePay;
    internal const string IpnSecret = "integration-ipn-secret";
    public FakeEmailSender EmailSender { get; } = new();

    public PaymentApiFactory(bool enableSePay = false)
    {
        _enableSePay = enableSePay;
        _connection.Open();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Database", "Host=integration-tests");
        builder.ConfigureTestServices(services =>
        {
            ServiceIntegrationAuthentication.Register(services);
            // Remove existing DbContext configurations
            services.RemoveAll<IDbContextOptionsConfiguration<ApplicationDbContext>>();
            services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
            services.RemoveAll<DbContextOptions>();
            services.RemoveAll<ApplicationDbContext>();

            // Use SQLite in-memory
            services.AddDbContext<ApplicationDbContext>(options =>
                options.UseSqlite(_connection.ConnectionString));

            // Replace SMTP with Fake
            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(EmailSender);
            services.AddSingleton<IPaymentTripClient, FakeTripClient>();
            if (_enableSePay)
            {
                services.RemoveAll<CheckoutOptions>();
                services.AddSingleton(new CheckoutOptions
                {
                    MerchantId = "integration-merchant",
                    MerchantSecretKey = "integration-merchant-secret",
                    IpnSecretKey = IpnSecret,
                    PublicBaseUrl = "https://ridelite.example.test"
                });
            }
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
        if (disposing)
        {
            _connection.Dispose();
        }
    }

    private sealed class FakeTripClient : IPaymentTripClient
    {
        private static readonly Dictionary<long, decimal> Fares = new()
        {
            [100] = 50000m,
            [101] = 60000m,
            [102] = 45000m,
            [104] = 30000m,
            [105] = 37881m,
            [200] = 100000m
        };

        public Task<decimal> GetPayableFareAsync(long tripId, CancellationToken cancellationToken) =>
            Task.FromResult(Fares[tripId]);

        public Task MarkPaidAsync(long tripId, long paymentId, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }
}

