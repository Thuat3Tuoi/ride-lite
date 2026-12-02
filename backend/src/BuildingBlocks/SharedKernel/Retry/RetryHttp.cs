using System.Net;
using System.Text.Json;

namespace BuildingBlocks.SharedKernel.Retry;

public static class RetryHttp
{
    public static bool IsTemporary(HttpStatusCode status) => status is HttpStatusCode.RequestTimeout
        or HttpStatusCode.TooManyRequests or HttpStatusCode.InternalServerError or HttpStatusCode.BadGateway
        or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout;

    public static bool IsTemporary(Exception exception, CancellationToken caller) =>
        exception is HttpRequestException http && (http.StatusCode is null || IsTemporary(http.StatusCode.Value))
        || exception is JsonException
        || exception is OperationCanceledException && !caller.IsCancellationRequested;
}
