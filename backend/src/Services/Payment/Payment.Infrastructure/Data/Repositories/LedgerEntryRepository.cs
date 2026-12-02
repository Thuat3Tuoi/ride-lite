using Microsoft.EntityFrameworkCore;
using Payment.Application.Abstractions.Data;
using Payment.Domain.Entities;
using Payment.Infrastructure.Data.DataContext;

namespace Payment.Infrastructure.Data.Repositories;

public sealed class LedgerEntryRepository : ILedgerEntryRepository
{
    private readonly ApplicationDbContext _context;

    public LedgerEntryRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<LedgerEntry?> GetByIdAsync(
        long id,
        CancellationToken cancellationToken = default)
    {
        return await _context.LedgerEntries
            .Include(l => l.Payment)
            .Include(l => l.Refund)
            .FirstOrDefaultAsync(l => l.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyList<LedgerEntry>> GetByPaymentIdAsync(
        long paymentId,
        CancellationToken cancellationToken = default)
    {
        var entries = await _context.LedgerEntries
            .Where(l => l.PaymentId == paymentId)
            .ToListAsync(cancellationToken);

        return entries.OrderByDescending(l => l.CreatedAt).ThenByDescending(l => l.Id).ToList();
    }

    public async Task<IReadOnlyList<LedgerEntry>> GetByRefundIdAsync(
        long refundId,
        CancellationToken cancellationToken = default)
    {
        var entries = await _context.LedgerEntries
            .Where(l => l.RefundId == refundId)
            .ToListAsync(cancellationToken);

        return entries.OrderByDescending(l => l.CreatedAt).ThenByDescending(l => l.Id).ToList();
    }

    public Task<LedgerEntry?> GetByEntryRefAsync(
        string entryRef,
        CancellationToken cancellationToken = default)
    {
        return _context.LedgerEntries.SingleOrDefaultAsync(
            l => l.EntryRef == entryRef,
            cancellationToken
        );
    }
}

