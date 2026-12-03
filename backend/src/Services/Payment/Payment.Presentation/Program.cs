using Payment.Infrastructure.Data.DataContext;
using Payment.Infrastructure.Services.Messaging;
using RideLite.Messaging;
using System.Text.Json.Serialization;
using BuildingBlocks.SharedKernel.Retry;
using RideLite.Security.Authentication;
using RideLite.Security.Authorization;
using RideLite.Security.ServiceTokens;
using Payment.Application.Features.Checkout;
using Payment.Application.Features.Checkout.SePayV2;
using Payment.Infrastructure;
using Payment.Infrastructure.Services.Trip;
using Payment.Infrastructure.Services.SePay;
using Payment.Presentation.ExceptionHandlers;
using Payment.Presentation.Workers;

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
builder.Services.AddRideLiteTelemetry(builder.Configuration, "ridelite-payment");
builder.Services.AddRideLiteMessaging<ApplicationDbContext, PaymentEventHandler>(builder.Configuration, "ridelite.payment");
var retryOptions = builder.Configuration.GetSection(RetryOptions.SectionName).Get<RetryOptions>() ?? new RetryOptions();
if (!retryOptions.IsValid())
{
    throw new InvalidOperationException("PaymentRetry options are invalid.");
}
builder.Services.AddSingleton(retryOptions);
builder.Services.AddSingleton<RetryExecutor>();
builder.Services.AddScoped<TripPaymentSynchronization>();
builder.Services.AddHostedService<TripPaymentSyncWorker>();
builder.Services.AddHttpClient<IPaymentTripClient, PaymentTripClient>("trip", client =>
{
    var baseUrl = builder.Configuration["Checkout:TripServiceUrl"] ?? "http://localhost:5001";
    client.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");
    client.Timeout = TimeSpan.FromSeconds(5);
}).AddHttpMessageHandler<ServiceAccessTokenHandler>();
builder.Services.AddHttpClient<ISePayOrderReader, SePayOrderReader>(client =>
{
    client.BaseAddress = new Uri("https://pgapi-sandbox.sepay.vn/");
    client.Timeout = TimeSpan.FromSeconds(8);
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
    .RedactLoggedHeaders(["Authorization"]);

builder.Services.AddScoped<SePayV2Checkout>();
builder.Services.AddHttpClient<ISePayV2Client, SePayV2Client>(client =>
{
    client.BaseAddress = new Uri("https://userapi-sandbox.sepay.vn/v2/");
    client.Timeout = TimeSpan.FromSeconds(8);
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
    .RedactLoggedHeaders(["Authorization"]);

// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();
app.Lifetime.ApplicationStarted.Register(RideLiteTelemetry.InitializePaymentOutcomes);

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
app.MapGet("/health/payments", Health);

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers().RequireAuthorization();

app.Run();

static IResult Health() => Results.Ok(new { status = "payment-service active" });

public partial class Program { }

