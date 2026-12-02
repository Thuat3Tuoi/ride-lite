using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace RideLite.Security.ServiceTokens;

public static class ServiceAccessTokenRegistration
{
    public static IServiceCollection AddServiceAccessTokens(this IServiceCollection services)
    {
        services.AddHttpClient(ClientCredentialsTokenClient.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(4))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IServiceAccessTokenClient, ClientCredentialsTokenClient>();
        services.TryAddSingleton<IServiceAccessTokenProvider, CachedServiceAccessTokenProvider>();
        services.AddTransient<ServiceAccessTokenHandler>();

        return services;
    }
}
