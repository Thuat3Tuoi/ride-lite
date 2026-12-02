using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace RideLite.Messaging;

public static class RideLiteTelemetry
{
    public const string SourceName = "RideLite";
    internal static readonly ActivitySource Source = new(SourceName);
    private static readonly Meter Meter = new(SourceName);
    public static readonly Histogram<double> MatchingDuration =
        Meter.CreateHistogram<double>("ridelite.matching.duration", "s");
    public static readonly Counter<long> BookingRequests = Meter.CreateCounter<long>("ridelite.booking.requests");
    public static readonly Counter<long> PaymentRequests = Meter.CreateCounter<long>("ridelite.payment.requests");

    public static IServiceCollection AddRideLiteTelemetry(
        this IServiceCollection services, IConfiguration configuration, string service)
    {
        var endpoint = configuration["OTEL_EXPORTER_OTLP_ENDPOINT"];
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            return services;
        }

        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(service))
            .WithTracing(tracing => tracing.AddSource(SourceName)
                .AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddOtlpExporter())
            .WithMetrics(metrics => metrics.AddMeter(SourceName)
                .AddView("ridelite.matching.duration", new ExplicitBucketHistogramConfiguration
                {
                    Boundaries = [0.005, 0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5, 10]
                })
                .AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddOtlpExporter());
        return services;
    }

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
