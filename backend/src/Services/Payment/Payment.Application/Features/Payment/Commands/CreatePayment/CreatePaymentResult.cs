namespace Payment.Application.Features.Payment.Commands.CreatePayment;

public sealed record CreatePaymentResult(
    long Id,
    long TripId,
    string PaymentMethod,
    decimal Amount,
    string Status,
    string? IdempotencyKey,
    DateTimeOffset CreatedAt,
    bool HasOnlineCheckout = false
);

