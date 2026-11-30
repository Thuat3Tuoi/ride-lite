using Yarp.ReverseProxy.Transforms;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
    .AddTransforms(context =>
    {
        // Services use this base path when generating links for gateway callers.
        context.AddRequestHeader("X-RideLite-PathBase", "/api", append: false);
    });

var app = builder.Build();

app.MapGet("/", () => "Hello World!");

app.MapGet("/api/health", () => Results.Ok(new
{
    status = "apigateway active"
}));

// Payment confirmation and the resulting Trip update use internal service endpoints.
app.MapPost("/api/payments/{id:long}/confirm-cash", () => Results.NotFound());
app.MapPost("/api/trips/{id:long}/mark-paid", () => Results.NotFound());

app.MapReverseProxy();

app.Run();
