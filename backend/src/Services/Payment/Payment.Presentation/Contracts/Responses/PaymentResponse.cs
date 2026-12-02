namespace Payment.Presentation.Contracts.Responses;

public sealed record PaymentResponse(
    long Id,
    long TripId,
    string PaymentMethod,
    string? ProviderCode,
    string? ProviderTransactionId,
    string? GatewayToken,
    decimal Amount,
    string? IdempotencyKey,
    string Status,
    DateTimeOffset? PaidAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? InvoiceNumber,
    string? ProviderOrderId,
    string? ProviderTransactionRecordId
);

