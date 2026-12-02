using RideLite.Messaging;
using RideLite.ApiGateway;
using RideLite.Security.Authentication;
using RideLite.Security.Authorization;
using Yarp.ReverseProxy.Transforms;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddRideLiteTelemetry(builder.Configuration, "ridelite-gateway");
builder.AddRideLiteAuthentication();
builder.Services.AddRideLiteAuthorization();
builder.Services.AddGatewayRateLimiting(builder.Configuration);
builder.Services.AddHttpClient<TripOverviewEndpoint>()
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false
    });

builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
    .AddTransforms(context =>
    {
        // Services use this base path when generating links for gateway callers.
        context.AddRequestHeader("X-RideLite-PathBase", "/api", append: false);
    });

var app = builder.Build();

app.UseRideLiteRequestLogging();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapGet("/", () => "Hello World!");

app.MapGet("/api/health", () => Results.Ok(new
{
    status = "apigateway active"
}));

app.MapGet("/api/auth/me", (HttpContext context) => Results.Ok(new
{
    issuer = context.User.FindFirst("iss")?.Value,
    subject = context.User.Identity?.Name,
    roles = RideLiteAccess.UserRoles.Where(context.User.IsInRole),
    riderId = context.User.RiderId(),
    driverId = context.User.DriverId()
})).RequireAuthorization(RideLiteAuthorization.UserPolicy)
    .RequireRateLimiting(GatewayRateLimiting.ApiPolicy);

app.MapGet("/api/trips/{id:long:min(1)}/overview",
    (long id, HttpContext context, TripOverviewEndpoint overview) => overview.GetAsync(id, context))
    .RequireAuthorization(RideLiteAuthorization.UserPolicy)
    .RequireRateLimiting(GatewayRateLimiting.ApiPolicy);

// Settlement updates reach Trip through the internal Payment Service call.
app.MapPost("/api/trips/{id:long}/mark-paid", () => Results.NotFound());

app.MapReverseProxy().RequireAuthorization(RideLiteAuthorization.UserPolicy);

app.Run();
