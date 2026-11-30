namespace Payment.Application.Features.Payment.Commands.CreatePayment;

public sealed record CreatePaymentCommand(
    long TripId,
    string PaymentMethod,
    decimal Amount,
    string? IdempotencyKey = null
);

