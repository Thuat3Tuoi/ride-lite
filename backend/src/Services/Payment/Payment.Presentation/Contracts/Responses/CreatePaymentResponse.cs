using System.Text.Json.Serialization;

namespace Payment.Presentation.Contracts.Responses;

public sealed record CreatePaymentResponse(
    long Id,
    long TripId,
    string PaymentMethod,
    decimal Amount,
    string Status,
    string? IdempotencyKey,
    DateTimeOffset CreatedAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CheckoutUrl = null
);

