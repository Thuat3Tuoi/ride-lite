using System.Globalization;
using System.Threading.RateLimiting;

using Microsoft.AspNetCore.RateLimiting;

using Yarp.ReverseProxy.Model;

namespace RideLite.ApiGateway;

internal static class GatewayRateLimiting
{
    public const string ApiPolicy = "Api";

    public static void AddGatewayRateLimiting(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddRateLimiter(options =>
        {
            AddPolicy(options, configuration, ApiPolicy, partitionByUser: true);
            AddPolicy(options, configuration, "SePayCheckoutReturn", partitionByUser: false);
            AddPolicy(options, configuration, "SePayIpn", partitionByUser: false);

            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, cancellationToken) =>
            {
                var response = context.HttpContext.Response;
                response.Headers.CacheControl = "no-store";
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    var seconds = Math.Max(1, Math.Ceiling(retryAfter.TotalSeconds));
                    response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
                }

                await Results.Problem(
                    statusCode: StatusCodes.Status429TooManyRequests,
                    title: "Too Many Requests",
                    detail: "The rate limit for this route was exceeded. Retry after the indicated delay.")
                    .ExecuteAsync(context.HttpContext);
            };
        });
    }

    private static void AddPolicy(
        RateLimiterOptions options,
        IConfiguration configuration,
        string policyName,
        bool partitionByUser)
    {
        var section = configuration.GetRequiredSection($"RateLimiting:{policyName}");
        var permitLimit = section.GetValue<int>("PermitLimit");
        var windowSeconds = section.GetValue<int>("WindowSeconds");
        if (permitLimit <= 0 || windowSeconds <= 0)
        {
            throw new InvalidOperationException($"{section.Path} requires positive PermitLimit and WindowSeconds values.");
        }

        options.AddPolicy(policyName, context =>
        {
            var endpoint = context.GetEndpoint();
            var route = endpoint?.Metadata.GetMetadata<RouteModel>()?.Config.RouteId
                ?? (endpoint as RouteEndpoint)?.RoutePattern.RawText;
            var subject = partitionByUser && context.User.Identity?.IsAuthenticated == true
                ? context.User.FindFirst("sub")?.Value
                : null;
            var client = subject ?? context.Connection.RemoteIpAddress?.ToString();

            return RateLimitPartition.GetFixedWindowLimiter(
                (route, IsUser: subject is not null, client),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = permitLimit,
                    Window = TimeSpan.FromSeconds(windowSeconds),
                    QueueLimit = 0,
                    AutoReplenishment = true
                });
        });
    }
}
