using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace RideLite.Messaging;

public static class RideLiteTelemetry
{
    public const string SourceName = "RideLite";
    private const string RequestLogCategory = "RideLite.Http";
    internal static readonly ActivitySource Source = new(SourceName);
    private static readonly Meter Meter = new(SourceName);
    public static readonly Histogram<double> MatchingDuration =
        Meter.CreateHistogram<double>("ridelite.matching.duration", "s");
    public static readonly Counter<long> BookingRequests = Meter.CreateCounter<long>("ridelite.booking.requests");
    public static readonly Counter<long> PaymentRequests = Meter.CreateCounter<long>("ridelite.payment.requests");

    public static IServiceCollection AddRideLiteTelemetry(
        this IServiceCollection services, IConfiguration configuration, string service)
    {
        if (!IsEnabled(configuration))
        {
            return services;
        }

        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(service))
            .WithLogging(logging => logging.AddOtlpExporter(), options =>
            {
                options.IncludeFormattedMessage = true;
                options.IncludeScopes = false;
            })
            .WithTracing(tracing => tracing.AddSource(SourceName)
                .AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddOtlpExporter())
            .WithMetrics(metrics => metrics.AddMeter(SourceName)
                .SetExemplarFilter(ExemplarFilterType.TraceBased)
                .AddView("ridelite.matching.duration", new ExplicitBucketHistogramConfiguration
                {
                    Boundaries = [0.005, 0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5, 10]
                })
                .AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddOtlpExporter());
        services.AddLogging(logging => logging.AddFilter<OpenTelemetryLoggerProvider>((category, level) =>
            level >= LogLevel.Information && (category == RequestLogCategory
                || category?.StartsWith("RideLite.Messaging.RabbitMqWorker", StringComparison.Ordinal) == true)));
        return services;
    }

    public static void UseRideLiteRequestLogging(this WebApplication app)
    {
        if (!IsEnabled(app.Configuration))
        {
            return;
        }

        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(RequestLogCategory);
        app.Use(async (context, next) =>
        {
            var route = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "(unmatched)";
            var statusCode = StatusCodes.Status500InternalServerError;
            try
            {
                await next(context);
                statusCode = context.Response.StatusCode;
            }
            finally
            {
                logger.LogInformation("HTTP {Method} {Route} returned {StatusCode}", context.Request.Method, route, statusCode);
            }
        });
    }

    private static bool IsEnabled(IConfiguration configuration) =>
        !string.IsNullOrWhiteSpace(configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]);

    internal static Activity? StartMessage(
        OutboxMessage message, string operation, ActivityKind kind, string? traceParent = null, string? traceState = null)
    {
        ActivityContext.TryParse(traceParent ?? message.TraceParent, traceState ?? message.TraceState, kind == ActivityKind.Consumer, out var parent);
        var activity = Source.StartActivity($"{message.Name} {operation}", kind, parent);
        activity?.SetTag("messaging.system", "rabbitmq");
        activity?.SetTag("messaging.message.id", message.Id.ToString());
        activity?.SetTag("ridelite.trip.id", message.TripId);
        return activity;
    }
}
