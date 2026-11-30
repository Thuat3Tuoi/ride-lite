using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Payment.Application.Features.Checkout;
using Payment.Integration.Tests.Infrastructure;
using Payment.Presentation.Contracts.Responses;
using Xunit;

namespace Payment.Integration.Tests.Controllers;

public sealed class PaymentMethodsControllerTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetMethods_ReturnsAvailableMethodsWithoutCatalogTables(bool sePayEnabled)
    {
        using var factory = new PaymentApiFactory();
        using var app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton(sePayEnabled
                ? new CheckoutOptions
                {
                    MerchantId = "sandbox-merchant",
                    MerchantSecretKey = "merchant-key",
                    IpnSecretKey = "ipn-key",
                    PublicBaseUrl = "https://example.test"
                }
                : new CheckoutOptions())));
        using var client = app.CreateClient();

        var result = await client.GetFromJsonAsync<PaymentMethodResponse[]>("/payment-methods");
        Assert.Equal(sePayEnabled ? ["CASH", "BANK_TRANSFER", "CARD", "NAPAS_BANK_TRANSFER"] : new[] { "CASH" },
            result!.Select(method => method.Code));

        using var oldOptions = await client.GetAsync("/payment-options");
        using var oldProviders = await client.GetAsync("/payment-providers");
        Assert.Equal(HttpStatusCode.NotFound, oldOptions.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, oldProviders.StatusCode);
    }
}
