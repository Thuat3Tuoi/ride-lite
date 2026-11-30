namespace Trip.Application.Features.Trip.Commands.RetryTripPayment;

public sealed record RetryTripPaymentResult(
    long Id,
    string Status,
    DateTimeOffset UpdatedAt,
    long? PaymentId = null,
    string? CheckoutUrl = null
);

