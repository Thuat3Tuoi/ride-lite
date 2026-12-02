using MatchingPricing.Infrastructure.Data.DataContext;
using MatchingPricing.Infrastructure.Services.Messaging;
using RideLite.Messaging;
using System.Text.Json.Serialization;
using RideLite.Security.Authentication;
using RideLite.Security.Authorization;
using RideLite.Security.ServiceTokens;
using MatchingPricing.Application.Features.Assignment;
using MatchingPricing.Application.Features.Pricing;
using MatchingPricing.Infrastructure;
using MatchingPricing.Infrastructure.Services.Assignment;
using MatchingPricing.Presentation.ExceptionHandlers;
using MatchingPricing.Presentation.Workers;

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
builder.Services.AddRideLiteTelemetry(builder.Configuration, "ridelite-matching");
builder.Services.AddRideLiteMessaging<ApplicationDbContext, MatchingEventHandler>(builder.Configuration, "ridelite.matching");
var matchingOptions = builder.Configuration.GetSection("DriverMatching").Get<DriverMatchingOptions>() ?? new();
if (matchingOptions.MaxRetries < 0)
{
    throw new InvalidOperationException("DriverMatching:MaxRetries must be non-negative.");
}

if (matchingOptions.OfferExpiryPollIntervalSeconds <= 0)
{
    throw new InvalidOperationException("DriverMatching:OfferExpiryPollIntervalSeconds must be positive.");
}

builder.Services.AddSingleton(matchingOptions);
builder.Services.AddScoped<AssignmentDispatch>();
builder.Services.AddHostedService<OfferExpiryWorker>();
var pricingOptions = builder.Configuration.GetSection("Pricing").Get<PricingOptions>() ?? new();
if (pricingOptions.SurgeMaxNearbyDrivers < 0 || pricingOptions.DiscountMinNearbyDrivers <= pricingOptions.SurgeMaxNearbyDrivers)
{
    throw new InvalidOperationException("Pricing requires 0 <= SurgeMaxNearbyDrivers < DiscountMinNearbyDrivers.");
}

builder.Services.AddSingleton(pricingOptions);
builder.Services.AddHttpClient<IDispatchTripClient, DispatchTripClient>(client =>
{
    var baseUrl = builder.Configuration["DriverMatching:TripServiceUrl"] ?? "http://localhost:5001";
    client.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");
    client.Timeout = TimeSpan.FromSeconds(5);
}).AddHttpMessageHandler<ServiceAccessTokenHandler>();

// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();

app.UseRideLiteRequestLogging();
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
app.MapGet("/health/drivers", Health);

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers().RequireAuthorization();

app.Run();

static IResult Health() => Results.Ok(new { status = "matchingpricing-service active" });

public partial class Program { }
