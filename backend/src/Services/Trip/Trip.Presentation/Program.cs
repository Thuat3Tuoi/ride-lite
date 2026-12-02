using Trip.Infrastructure.Data.DataContext;
using Trip.Infrastructure.Services.Messaging;
using RideLite.Messaging;
using System.Text.Json.Serialization;
using BuildingBlocks.SharedKernel.Retry;
using RideLite.Security.Authentication;
using RideLite.Security.Authorization;
using RideLite.Security.ServiceTokens;
using Trip.Application.Abstractions.Data;
using Trip.Application.Abstractions.Payment;
using Trip.Application.Abstractions.Pricing;
using Trip.Application.Features.Checkout;
using Trip.Application.Features.DriverRelease;
using Trip.Infrastructure;
using Trip.Infrastructure.Services.Payment;
using Trip.Infrastructure.Services.Pricing;
using Trip.Presentation.ExceptionHandlers;
using Trip.Presentation.Workers;

var builder = WebApplication.CreateBuilder(args);
builder.AddRideLiteAuthentication();
builder.Services.AddRideLiteAuthorization();
builder.Services.AddServiceAccessTokens();

// Presentation
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

// Infrastructure
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddRideLiteTelemetry(builder.Configuration, "ridelite-trip");
builder.Services.AddRideLiteMessaging<ApplicationDbContext, TripEventHandler>(builder.Configuration, "ridelite.trip");
var retryOptions = builder.Configuration.GetSection(RetryOptions.SectionName).Get<RetryOptions>() ?? new RetryOptions();
if (!retryOptions.IsValid())
{
    throw new InvalidOperationException("PaymentRetry options are invalid.");
}
builder.Services.AddSingleton(retryOptions);
builder.Services.AddSingleton<RetryExecutor>();
builder.Services.AddScoped<TripCheckoutCoordinator>();
builder.Services.AddHostedService<TripCheckoutWorker>();

var driverReleaseOptions = builder.Configuration.GetSection("DriverReleaseRetry").Get<RetryOptions>() ?? new RetryOptions();
if (!driverReleaseOptions.IsValid())
{
    throw new InvalidOperationException("DriverReleaseRetry options are invalid.");
}
builder.Services.AddScoped(services => new DriverReleaseDelivery(
    services.GetRequiredService<ITripRepository>(), services.GetRequiredService<ITripMatchingClient>(),
    new RetryExecutor(driverReleaseOptions, services.GetRequiredService<TimeProvider>())));
builder.Services.AddHostedService(services => new DriverReleaseWorker(
    services.GetRequiredService<IServiceScopeFactory>(), driverReleaseOptions,
    services.GetRequiredService<TimeProvider>(), services.GetRequiredService<ILogger<DriverReleaseWorker>>()));

builder.Services.AddHttpClient<MatchingPricingClient>(client =>
    ConfigureServiceClient(client, builder.Configuration["Services:MatchingPricingUrl"] ?? "http://localhost:5002"))
    .AddHttpMessageHandler<ServiceAccessTokenHandler>();
builder.Services.AddScoped<IPricingService>(services => services.GetRequiredService<MatchingPricingClient>());
builder.Services.AddScoped<ITripMatchingClient>(services => services.GetRequiredService<MatchingPricingClient>());
builder.Services.AddHttpClient<ITripPaymentClient, TripPaymentClient>(client =>
    ConfigureServiceClient(client, builder.Configuration["Services:PaymentUrl"] ?? "http://localhost:5003"))
    .AddHttpMessageHandler<ServiceAccessTokenHandler>();

// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();

app.Use(async (context, next) =>
{
    await next(context);
    if (HttpMethods.IsPost(context.Request.Method) && context.Request.Path == "/trips")
    {
        RideLiteTelemetry.BookingRequests.Add(1,
            new KeyValuePair<string, object?>("outcome", context.Response.StatusCode < 400 ? "success" : "failed"));
    }
});
app.UseExceptionHandler();
app.Use(async (context, next) =>
{
    if (context.Request.Headers["X-RideLite-PathBase"] == "/api")
    {
        context.Request.PathBase = "/api";
    }

    await next(context);
});

app.MapGet("/health", Health);
app.MapGet("/health/trips", Health);

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers().RequireAuthorization();

app.Run();

static IResult Health() => Results.Ok(new { status = "trip-service active" });

static void ConfigureServiceClient(HttpClient client, string baseUrl)
{
    client.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");
    client.Timeout = TimeSpan.FromSeconds(8);
}

public partial class Program { }
