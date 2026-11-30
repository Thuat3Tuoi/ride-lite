using System.Text.Json.Serialization;
using MatchingPricing.Application.Features.Assignment;
using MatchingPricing.Infrastructure;
using MatchingPricing.Infrastructure.Services.Assignment;
using MatchingPricing.Presentation.ExceptionHandlers;

var builder = WebApplication.CreateBuilder(args);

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
var matchingOptions = builder.Configuration.GetSection("DriverMatching").Get<DriverMatchingOptions>() ?? new();
if (matchingOptions.MaxRetries < 0)
{
    throw new InvalidOperationException("DriverMatching:MaxRetries must be non-negative.");
}

builder.Services.AddSingleton(matchingOptions);
builder.Services.AddHttpClient<IDispatchTripClient, DispatchTripClient>(client =>
{
    var baseUrl = builder.Configuration["DriverMatching:TripServiceUrl"] ?? "http://localhost:5001";
    client.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");
    client.Timeout = TimeSpan.FromSeconds(5);
});

// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();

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

app.UseAuthorization();

app.MapControllers();

app.Run();

static IResult Health() => Results.Ok(new { status = "matchingpricing-service active" });

public partial class Program { }
