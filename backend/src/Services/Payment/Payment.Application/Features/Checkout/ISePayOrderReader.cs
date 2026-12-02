namespace Payment.Application.Features.Checkout;

public interface ISePayOrderReader
{
    Task<SePayOrder?> GetOrderAsync(string orderReference, CancellationToken cancellationToken);
}

public sealed record SePayOrder(
    string? OrderId,
    string? OrderInvoiceNumber,
    string? OrderStatus,
    string? OrderCurrency,
    decimal? OrderAmount,
    IReadOnlyList<SePayTransaction>? Transactions);

public sealed record SePayTransaction(
    string? Id,
    string? TransactionId,
    string? TransactionType,
    string? TransactionStatus,
    string? PaymentMethod,
    string? TransactionCurrency,
    decimal? TransactionAmount);
