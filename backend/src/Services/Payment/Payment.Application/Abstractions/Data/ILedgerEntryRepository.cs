using Payment.Domain.Entities;

namespace Payment.Application.Abstractions.Data;

public interface ILedgerEntryRepository
{
    Task<LedgerEntry?> GetByIdAsync(
        long id,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LedgerEntry>> GetByPaymentIdAsync(
        long paymentId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LedgerEntry>> GetByRefundIdAsync(
        long refundId,
        CancellationToken cancellationToken = default);

    Task<LedgerEntry?> GetByEntryRefAsync(
        string entryRef,
        CancellationToken cancellationToken = default);
}

