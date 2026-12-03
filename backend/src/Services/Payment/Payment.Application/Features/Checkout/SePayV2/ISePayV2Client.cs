namespace Payment.Application.Features.Checkout.SePayV2;

public interface ISePayV2Client
{
    Task<SePayV2Order> OpenOrderAsync(Guid bankAccountId, string code, long amount, CancellationToken cancellationToken);
    Task<SePayV2Order> GetOrderAsync(Guid bankAccountId, Guid orderId, CancellationToken cancellationToken);
    Task<SePayV2Transaction[]> FindIncomingAsync(Guid bankAccountId, string reference, CancellationToken cancellationToken);
    Task<SePayV2Refund> SubmitRefundAsync(Guid bankAccountId, Guid orderId, Guid transactionId, long amount, string key,
        CancellationToken cancellationToken);
    Task<SePayV2Refund> GetRefundAsync(Guid bankAccountId, string reference, CancellationToken cancellationToken);
}

public sealed record SePayV2Order(Guid Id, string? OrderCode, long Amount, long PaidAmount, string? Status,
    string? VaNumber, string? BankName, string? QrCodeUrl, SePayV2VirtualAccount[]? Va);

public sealed record SePayV2VirtualAccount(string? VaNumber, long Amount, string? Status);

public sealed record SePayV2Transaction(Guid Id, Guid BankAccountId, string? Va, string? TransferType,
    string? ReferenceNumber, long AmountIn);

public sealed record SePayV2Refund(string? RefundId, string? OrderType, Guid OrderId, Guid TransactionId, long Amount,
    string? Currency, string? Status);
