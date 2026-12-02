using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace RideLite.ApiGateway;

internal sealed class TripOverviewEndpoint(HttpClient client, IConfiguration configuration)
{
    public async Task<IResult> GetAsync(long id, HttpContext context)
    {
        context.Response.Headers.CacheControl = "no-store";
        var authorization = AuthenticationHeaderValue.Parse(context.Request.Headers.Authorization.ToString());
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
        deadline.CancelAfter(TimeSpan.FromSeconds(5));
        var cancellationToken = deadline.Token;

        try
        {
            var (tripStatus, trip) = await GetFromServiceAsync<JsonElement>(
                "trip-cluster", "trip-service", $"trips/{id}", authorization, cancellationToken);

            if (tripStatus == HttpStatusCode.NotFound)
            {
                return Results.NotFound();
            }

            if (tripStatus != HttpStatusCode.OK)
            {
                return UpstreamFailure(tripStatus);
            }

            var tripReference = trip.Deserialize<TripReference>(JsonSerializerOptions.Web);
            if (tripReference?.Id != id || tripReference.DriverId is <= 0 || tripReference.PaymentId is <= 0)
            {
                return BadGateway();
            }

            var driverPath = tripReference.DriverId is long driverId ? $"drivers/{driverId}/trips/{id}" : null;
            var paymentPath = tripReference.PaymentId is long paymentId ? $"payments/{paymentId}" : $"payments?tripId={id}";
            var driverTask = GetFromServiceAsync<DriverSummary>(
                "matching-pricing-cluster", "matching-pricing-service", driverPath, authorization, cancellationToken);
            var paymentTask = GetFromServiceAsync<PaymentSummary>(
                "payment-cluster", "payment-service", paymentPath, authorization, cancellationToken);
            await Task.WhenAll(driverTask, paymentTask);

            var (driverStatus, driver) = await driverTask;
            if (driverStatus != HttpStatusCode.OK)
            {
                return UpstreamFailure(driverStatus);
            }

            var (paymentStatus, payment) = await paymentTask;
            var paymentNotCreated = paymentStatus == HttpStatusCode.NotFound && tripReference.PaymentId is null;
            if (paymentStatus != HttpStatusCode.OK && !paymentNotCreated)
            {
                return UpstreamFailure(paymentStatus);
            }

            if (driverPath is not null && (driver is null || driver.Id != tripReference.DriverId
                || string.IsNullOrWhiteSpace(driver.FullName)))
            {
                return BadGateway();
            }

            if (!paymentNotCreated && (payment?.TripId != id || payment.Id <= 0
                || (tripReference.PaymentId is long expectedPaymentId && payment.Id != expectedPaymentId)
                || string.IsNullOrWhiteSpace(payment.PaymentMethod) || string.IsNullOrWhiteSpace(payment.Status)))
            {
                return BadGateway();
            }

            return Results.Ok(new { trip, driver, payment });
        }
        catch (OperationCanceledException) when (!context.RequestAborted.IsCancellationRequested)
        {
            return Results.Problem(statusCode: StatusCodes.Status504GatewayTimeout,
                title: "A service timed out while loading the trip overview.");
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException)
        {
            return BadGateway();
        }
    }

    private async Task<(HttpStatusCode Status, T? Data)> GetFromServiceAsync<T>(
        string cluster, string destination, string? path, AuthenticationHeaderValue authorization,
        CancellationToken cancellationToken)
    {
        if (path is null)
        {
            return (HttpStatusCode.OK, default);
        }

        var address = configuration[$"ReverseProxy:Clusters:{cluster}:Destinations:{destination}:Address"];
        if (!Uri.TryCreate(address, UriKind.Absolute, out var baseAddress)
            || baseAddress.Scheme is not ("http" or "https"))
        {
            return (HttpStatusCode.BadGateway, default);
        }

        var uri = new Uri(baseAddress, path);
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Authorization = authorization;
        using var response = await client.SendAsync(request, cancellationToken);
        if (response.StatusCode != HttpStatusCode.OK)
        {
            return (response.StatusCode, default);
        }

        var data = await response.Content.ReadFromJsonAsync<T>(cancellationToken);
        return (response.StatusCode, data);
    }

    private static IResult UpstreamFailure(HttpStatusCode status) => status switch
    {
        HttpStatusCode.Unauthorized => Results.Challenge(),
        HttpStatusCode.Forbidden => Results.Forbid(),
        _ => BadGateway()
    };

    private static IResult BadGateway() =>
        Results.Problem(statusCode: StatusCodes.Status502BadGateway,
            title: "Could not load the trip overview from its services.");

    private sealed record TripReference(long Id, long? DriverId, long? PaymentId);
    private sealed record DriverSummary(long Id, string FullName);
    private sealed record PaymentSummary(long Id, long TripId, string PaymentMethod, decimal Amount, string Status,
        DateTimeOffset? PaidAt);
}
