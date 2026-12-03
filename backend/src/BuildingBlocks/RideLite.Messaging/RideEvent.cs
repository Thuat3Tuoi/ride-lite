using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RideLite.Messaging;

public static class RideEventNames
{
    public const string TripAccepted = "trip.accepted";
    public const string RideCompleted = "trip.ride-completed";
    public const string RideCancelled = "trip.ride-cancelled";
    public const string TripPaymentRequested = "trip.payment-requested";
    public const string PaymentCheckoutOpened = "payment.checkout-opened";
    public const string PaymentCheckoutRejected = "payment.checkout-rejected";
    public const string PaymentSettled = "payment.settled";
    public const string CompensationRequested = "trip.compensation-requested";
    public const string CompensationRefundOpened = "payment.compensation-refund-opened";
    public const string CompensationRefundFailed = "payment.compensation-refund-failed";
    public const string CompensationRefundSettled = "payment.compensation-refund-settled";
}

public sealed record DriverAssigned(long DriverId);
public sealed record TripPaymentRequested(string PaymentMethod, decimal Amount);
public sealed record PaymentCheckoutOpened(Guid AttemptId, long PaymentId, bool AwaitingPayment);
public sealed record PaymentCheckoutRejected(Guid AttemptId, bool Conflict, string Reason);
public sealed record PaymentSettled(long PaymentId, decimal Amount);
public sealed record CompensationRequested(Guid CompensationId, long PaymentId, decimal Amount);
public sealed record CompensationRefund(Guid CompensationId, long PaymentId, long RefundId, decimal Amount)
{
    internal const string KeyPrefix = "trip-compensation:";

    public static string RefundKey(Guid compensationId) => KeyPrefix + compensationId.ToString("N");

    public static bool TryGetCompensationId(string key, out Guid compensationId)
    {
        compensationId = default;
        return key.StartsWith(KeyPrefix, StringComparison.Ordinal)
            && Guid.TryParseExact(key.AsSpan(KeyPrefix.Length), "N", out compensationId);
    }
}

public sealed class OutboxMessage
{
    public Guid Id { get; init; }
    public string Name { get; init; } = "";
    public long TripId { get; init; }
    public string Payload { get; init; } = "";
    public string? TraceParent { get; init; }
    public string? TraceState { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    [JsonIgnore]
    public DateTimeOffset? PublishedAt { get; set; }

    public static OutboxMessage Create<T>(string name, long tripId, T payload, Guid? id = null) => new()
    {
        Id = id ?? Guid.NewGuid(),
        Name = name,
        TripId = tripId,
        Payload = JsonSerializer.Serialize(payload),
        TraceParent = Activity.Current?.IdFormat == ActivityIdFormat.W3C ? Activity.Current.Id : null,
        TraceState = Activity.Current?.TraceStateString,
        CreatedAt = DateTimeOffset.UtcNow
    };

    public T Read<T>() where T : class =>
        JsonSerializer.Deserialize<T>(Payload) ?? throw new JsonException("Event payload is missing.");
}

public sealed class InboxMessage
{
    public Guid Id { get; init; }
    public string Name { get; init; } = "";
    public long TripId { get; init; }
    public DateTimeOffset ProcessedAt { get; init; }
}

public interface IRideEventHandler
{
    Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken);
}
