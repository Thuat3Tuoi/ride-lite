using PaymentEntity = Payment.Domain.Entities.Payment;

namespace Payment.Application.Abstractions.Data;

public interface IPaymentRepository
{
    Task<PaymentEntity?> GetByIdAsync(
        long id,
        CancellationToken cancellationToken = default);

    Task<PaymentEntity?> GetByTripIdAsync(
        long tripId,
        CancellationToken cancellationToken = default);

    Task<PaymentEntity?> GetByIdempotencyKeyAsync(
        string idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<PaymentEntity?> GetByInvoiceNumberAsync(
        string invoiceNumber,
        CancellationToken cancellationToken = default);

    Task<PaymentEntity?> GetBySePayVirtualAccountAsync(
        Guid bankAccountId, string virtualAccount, CancellationToken cancellationToken);

    Task<PaymentEntity?> FindTripCheckoutAsync(
        long tripId, string idempotencyKey, CancellationToken cancellationToken);

    Task<bool> ExistsByIdempotencyKeyAsync(
        string idempotencyKey,
        CancellationToken cancellationToken = default);

    Task AddAsync(
        PaymentEntity payment,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(
        CancellationToken cancellationToken = default);

    Task SaveSettlementAsync(
        PaymentEntity payment,
        CancellationToken cancellationToken = default);
}
