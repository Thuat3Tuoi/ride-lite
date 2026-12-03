using System.Security.Claims;
using System.Text.Encodings.Web;

using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;

using RideLite.Security.Authorization;
using RideLite.Security.ServiceTokens;

internal sealed class ServiceIntegrationAuthentication(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    private const string TestScheme = "IntegrationTest";

    public static void Register(IServiceCollection services)
    {
        services.AddAuthentication(options => options.DefaultScheme = TestScheme)
            .AddScheme<AuthenticationSchemeOptions, ServiceIntegrationAuthentication>(TestScheme, _ => { });

        services.ConfigureAll<HttpClientFactoryOptions>(options => options.HttpMessageHandlerBuilderActions.Add(builder =>
        {
            var handler = builder.AdditionalHandlers.OfType<ServiceAccessTokenHandler>().SingleOrDefault();
            if (handler is not null)
            {
                builder.AdditionalHandlers.Remove(handler);
                handler.Dispose();
            }
        }));
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var actor = Request.Headers["X-Integration-Test-Actor"].ToString();
        if (actor == "anonymous")
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        Claim[] claims = actor.Split(':') switch
        {
            [RideLiteAccess.Rider, var id] => [new("role", RideLiteAccess.Rider), new("rider_id", id)],
            [RideLiteAccess.Driver, var id] => [new("role", RideLiteAccess.Driver), new("driver_id", id)],
            _ => [new("sub", "integration-operator"), new("role", RideLiteAccess.Operator), new("role", RideLiteAccess.TripService),
                new("role", RideLiteAccess.MatchingService), new("role", RideLiteAccess.PaymentService)]
        };
        var identity = new ClaimsIdentity(claims, TestScheme, "sub", "role");
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), TestScheme)));
    }
}
