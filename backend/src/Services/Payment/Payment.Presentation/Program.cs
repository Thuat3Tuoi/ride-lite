using System.Text.Json.Serialization;
using Payment.Application.Features.Checkout;
using Payment.Infrastructure;
using Payment.Infrastructure.Services.Trip;
using Payment.Presentation.ExceptionHandlers;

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
builder.Services.AddHttpClient<IPaymentTripClient, PaymentTripClient>(client =>
{
    var baseUrl = builder.Configuration["Checkout:TripServiceUrl"] ?? "http://localhost:5001";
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
app.MapGet("/health/payments", Health);

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseAuthorization();

app.MapControllers();

app.Run();

static IResult Health() => Results.Ok(new { status = "payment-service active" });

public partial class Program { }

